# Architecture

Written from the code in this repository. Where something is designed but not executed, it says so.

## 1. Solution and module boundaries

```
Domain          entities, enums, Guard, DomainException. References nothing but Identity's POCOs.
Application     contracts (interfaces), DTOs, pure services: LoyaltyCalculator, QrTokenService.
Infrastructure  AppDbContext, Identity stores, JWT issuing, LoyaltyEngine, wallet services, workers.
Api             controllers, middleware, Program.cs.
```

Dependencies point inward: `Api → Infrastructure → Application → Domain`.

The one pragmatic compromise: `Domain` references `Microsoft.Extensions.Identity.Stores` so `User`
and `Role` derive from `IdentityUser<Guid>` / `IdentityRole<Guid>` instead of duplicating Identity's
columns in a parallel table. This keeps one user table and one role table.

Modules (tenancy, organization, customers, loyalty, wallet, engagement) are folders and namespaces
inside those four projects. Splitting each into its own csproj would add build time without adding a
boundary that the compiler enforces any better.

## 2. Multi-tenancy

Isolation is enforced in the data layer, not in controllers.

**Tenant column.** Every tenant-owned entity implements `ITenantOwned` (via `TenantEntity`) and
carries a `Guid TenantId`. `Tenant` itself is the root and is not tenant-owned.

**Global query filter.** `AppDbContext.OnModelCreating` walks every entity type, and for each
`ITenantOwned` type attaches:

```csharp
e => e.TenantId == CurrentTenantId
```

`CurrentTenantId` reads `ITenantContext`, which is populated from the JWT's `tenant_id` claim by
`TenantResolutionMiddleware`. When no tenant is resolved the value is `Guid.Empty`, which matches no
row: a request that loses its tenant sees nothing rather than everything. Failing closed is the
point.

**The client is never trusted for the tenant.** There is no header, query-string or body parameter
that sets a tenant. `TenantIsolationTests.A_tenant_id_sent_by_the_client_is_ignored` sends a
`X-Tenant-Id` header and a `?tenantId=` query string naming another tenant and proves the response
is unchanged.

**Database constraints as a second line.** Composite unique indexes on `(TenantId, CardNumber)`,
`(TenantId, Phone)`, `(TenantId, IdempotencyKey)`, `(TenantId, Nonce)`, `(TenantId, Slug)`-style
pairs make cross-tenant collisions impossible even if application code were wrong.

**Roles.** Identity ships a global unique index on `Role.NormalizedName`. Every tenant needs its own
"Owner" and "Staff", so that index is relaxed to non-unique and replaced with a unique
`(TenantId, NormalizedName)`.

**Row-level security.** *Not implemented.* PostgreSQL RLS policies would be the belt to this
braces. The intended design is a `SET LOCAL app.tenant_id` per transaction plus a policy
`USING (tenant_id = current_setting('app.tenant_id')::uuid)` on each tenant table. It is not in the
codebase, so tenant isolation today rests on the query filter and the indexes above.

## 3. Identity and tokens

ASP.NET Core Identity for password hashing and user storage. Sign-in verifies with
`CheckPasswordAsync` and issues:

- **Access token**: compact JWS, HS256, 30 minutes. Claims: `sub`, `email`, `name`, `tenant_id`,
  `role[]`, `perm[]`, `employee_id`, `branch_id`, `jti`.
- **Refresh token**: 48 random bytes, base64url. Only the SHA-256 hex of it is stored. Rotation
  retires the presented token and links it to its replacement (`ReplacedByTokenHash`), so reuse is
  both refused and visible in the record.

Emails are globally unique, so sign-in finds the tenant from the user record rather than asking the
client which tenant it wants.

Authorization is permission-based. `PermissionPolicyProvider` turns `[Authorize(Policy =
"perm:scanner.scan")]` into a policy on the fly, so the 18 permissions in `PermissionCatalog` do not
need 18 named policies. Permissions are resolved at login and travel in the token, so authorization
is a claim comparison and never a database round trip.

## 4. The loyalty engine

`Infrastructure/Services/LoyaltyEngine.cs`.

**Two tables, two jobs.** `LoyaltyTransaction` is the truth: append-only, one row per balance
change, carrying the delta and the balance *after* it. `LoyaltyLedger` is the current balance and is
a cache of that history.

**Append-only is enforced, not just documented.** `AppDbContext.GuardAppendOnly` throws if any
`LoyaltyTransaction` enters `Modified` or `Deleted`. A correction is a new
`LoyaltyTransactionType.Reversal` row pointing at the original through `ReversalOfTransactionId`.
"Has this been reversed?" is a query for a reversal row, so nothing on the original is ever touched.
`LoyaltyEngineTests.The_ledger_is_append_only` proves the guard fires.

**Atomic balance updates.** A scan loads the ledger, computes the new balance, and writes the
transaction plus the ledger in one database transaction. `LoyaltyLedger.Version` is an optimistic
concurrency token, so two phones scanning the same card cannot both write balance 5. A
`DbUpdateConcurrencyException` triggers a retry against a fresh read, up to three attempts.

**No overdraft.** `LoyaltyCalculator.ApplyDelta` refuses a balance below zero. A spend larger than
the balance is a bug or an attack, not an overdraft.

**Idempotency.** A unique index on `(TenantId, IdempotencyKey)` in the ledger table is the
mechanism, not a dictionary. The first write commits; a duplicate insert violates the constraint,
the engine catches it, re-reads the original entry and returns it with `IsReplay = true`. This holds
under a race, which an application-level check would not.

**Expiration.** Points carry `ExpiresAt` at the time they are earned.
`PointsExpiryBackgroundService` runs every six hours per tenant and writes one `Expiry` transaction
per affected card. The amount that lapses is the sum of positive point entries whose expiry has
passed, capped at the balance the card still holds. *Batch-level FIFO consumption is not
implemented*: the ledger does not track which specific points a redemption consumed. That is a
deliberate, documented simplification, not an accident.

**Redemption.** `LoyaltyCalculator.CheckRedemption` is pure and unit tested: reward status, validity
window, stock, per-customer limit, and balance. A successful redemption writes a
`RewardRedemption` with a collection code and a negative ledger entry in the same transaction.

## 5. Wallet synchronisation

The wallet is never in the loyalty transaction.

A scan commits the ledger and balance first. Then `WalletSyncOutbox` writes a `WalletSyncJob` row —
one per wallet platform the tenant has actually configured. `WalletSyncBackgroundService` polls that
outbox, resolves the tenant for each job, and calls the provider outside any loyalty transaction.

Consequence, stated plainly: a Google or Apple outage delays a pass refresh and cannot fail a stamp.
A crash in the gap between the ledger commit and the outbox write loses one pass refresh, which the
next scan corrects. It can never lose or duplicate a stamp. Putting the outbox row in the same
transaction would be stricter; this design was chosen to keep the wallet entirely off the critical
path.

Failed jobs back off exponentially and stop after five attempts with status `Dead`.

## 6. Google Wallet

`Infrastructure/Wallet/GoogleWalletService.cs`.

- **Class JSON** (`loyaltyClass`): id, issuerName, programName, reviewStatus, colours, country,
  localized name, logo, terms link.
- **Object JSON** (`loyaltyObject`): id, classId, accountName, accountId (the card number),
  loyaltyPoints balance, QR barcode, progress text.
- **Save-to-Wallet JWT**: real RS256 over the service-account RSA key, `aud: "google"`,
  `typ: "savetowallet"`, with the loyalty object embedded in `payload.loyaltyObjects`. This is
  exactly what `https://pay.google.com/gp/v/save/{jwt}` consumes. It is testable without a Google
  account, and a test does exactly that: sign, verify the signature against the public key, decode
  the payload, assert the object inside.
- **Publishing**: a real service-account JWT-bearer grant against `oauth2.googleapis.com/token`,
  then `POST /loyaltyClass` or `/loyaltyObject`. Requires an issuer account Google has approved.

What must be true before Google Wallet can be called working: a Google Cloud project with the
Wallet API enabled, a service account with a JSON key, and **an issuer account approved by Google**,
which is tied to a registered business. Creating the project and the service account is free;
approval is Google's review.

## 7. Apple Wallet

`Infrastructure/Wallet/AppleWalletService.cs`.

- **pass.json**: `formatVersion`, `passTypeIdentifier`, `serialNumber`, `teamIdentifier`,
  `webServiceURL`, `authenticationToken`, `barcode`/`barcodes` (PKBarcodeFormatQR), and a `storeCard`
  with the balance as the primary field. Real, and tested.
- **manifest.json**: SHA-1 of every file in the package except `manifest.json` and `signature`.
  Real, and tested.
- **Signature**: detached PKCS#7 over `manifest.json` using the Pass Type ID certificate plus
  Apple's WWDR intermediate, packaged with the other files into a `.pkpass` zip.
- **PassKit web service**: register / unregister a device, list updated passes, fetch the latest
  pass, and accept logs. Devices authenticate with `Authorization: ApplePass <token>`; the token is
  derived from the pass id with HMAC so it is stable for the life of the pass. The tenant is
  resolved from the pass record itself, never from the caller.

Without a certificate the service throws `WalletNotConfiguredException` and the API returns 501 with
the reason. **It never returns an unsigned or fake pass.** What must be true before Apple Wallet can
be called working: an Apple Developer Program membership (99 USD/year, in the business owner's
name), a Pass Type ID, and a signing certificate exported as `.p12`.

## 8. The QR token

`Application/Services/QrTokenService.cs`.

Payload is `{"c": cardNumber, "n": nonce, "e": unixExpiry, "v": 1}`, HMAC-SHA256 signed, encoded
`base64url(payload).base64url(signature)`.

- **Only an opaque card reference** travels. No customer id, no tenant id, no balance. A photograph
  of a phone screen yields a lookup key and nothing else.
- **Short-lived**: 60 seconds by default, per tenant in `TenantSettings.QrTokenLifetimeSeconds`.
- **Fixed-time comparison** of the signature, so the check cannot be timed.
- **Single use**: the nonce is inserted into `QrTokenUsage` under a unique `(TenantId, Nonce)`
  index. A second scan of the same token cannot commit and gets 409 `duplicate_scan`.
- **The browser is never trusted.** The scanner endpoint accepts a token, not a card, a balance or a
  tenant. Whatever the page claims, the server re-reads the card from the database inside the
  caller's tenant.

## 9. The browser scanner

The staff page is a Next.js route, not part of this backend. What the backend requires of it:

- The camera is opened with `getUserMedia({ video: { facingMode: "environment" } })` for the rear
  camera, and the user must grant permission. A denied permission falls back to manual entry.
- Decoding is client-side (BarcodeDetector where available, a WASM decoder otherwise), QR only.
- Every scan sends the token to `POST /api/scanner/validate` first, so staff see the customer and
  balance before committing anything.
- **Duplicate-scan prevention** is server-side: the nonce is burned on the first validate. A client
  that retries the same token gets 409, which the UI should render as "ask the customer to refresh".
- **Manual fallback**: `POST /api/scanner/lookup` takes a phone number or the card number printed
  under the QR, resolved inside the caller's tenant only.
- Staff scan with their own login, so every ledger entry records `EmployeeId` and `BranchId`.
- The scanner is rate limited to 60 requests per minute per employee.

## 10. External dependencies

| Dependency | Needed for | Cost | Blocked until |
| --- | --- | --- | --- |
| PostgreSQL 16+ | production database | free (self-host) or managed | nothing, but no server existed in the build environment |
| .NET 10 hosting | running the API | free (self-host) or paid | nothing |
| Domain name + TLS | public enrollment links, Apple `webServiceURL` | ~10-15 USD/year | owner buys |
| Google Cloud project | Wallet API, service account | free to create | owner creates it |
| **Google Wallet issuer approval** | any real Google pass | free, but **Google must approve** | Google reviews the business |
| **Apple Developer Program** | any signed `.pkpass` | **99 USD/year** | owner enrols in their own name |
| Redis | shared rate limiting and cache across instances | free (self-host) or managed | not required for one instance; not used yet |
| S3-compatible storage | logo and hero images | varies | owner chooses a bucket |
| Secret manager | the two signing keys, Google key, Apple certificate | varies | owner chooses (vault, Key Vault, Doppler, env) |

Nothing in the codebase fakes any of these. A wallet that is not configured returns 501 with the
missing requirement named.

## 11. Roadmap, with exit tests

**Phase 1 — the slice (this repository).**
Exit test: a tenant registers, a customer enrolls from the public page, staff validate the card, add
three stamps, read back a balance of 3, redeem a reward, and a replayed scan is refused. Automated:
`VerticalSliceTests.Register_tenant_then_scan_and_redeem_works_end_to_end`.

**Phase 2 — real Google Wallet.**
Exit test: a real card added to Google Wallet on a real phone shows the correct stamp count, and a
stamp taken in the dashboard updates the pass without reopening the app.

**Phase 3 — real Apple Wallet.**
Exit test: a signed `.pkpass` installs on a real iPhone, and after a stamp the device receives a push
and refetches the updated pass.

**Phase 4 — multi-branch operations.**
Exit test: two branches scan the same card, both entries attribute the right employee and branch,
and a branch manager's token cannot read the other branch's staff.

**Phase 5 — campaigns and notifications.**
Exit test: a campaign targets customers with a balance above a threshold, the audience count matches
a direct query, and a send is idempotent on retry.

**Phase 6 — billing.**
Exit test: a subscription moves trialing → active on a real payment, the seat limit is enforced, and
a cancelled tenant is read-only.

## 12. What is verified and what is not

Verified by running here:

- `dotnet build` on the whole solution: 0 errors.
- 49 tests pass: 38 unit, 11 integration through the real ASP.NET Core pipeline.
- The full slice over HTTP, including tenant isolation, permission enforcement, refresh rotation,
  idempotent replay, duplicate-scan rejection, and the append-only ledger guard.
- Google Save-to-Wallet JWT signing, verified by checking the RSA signature in a test.
- Apple `pass.json` and `manifest.json` generation.

Not verified, and why:

| Item | Why not | What would prove it |
| --- | --- | --- |
| PostgreSQL (Npgsql) behaviour | no PostgreSQL server in the build environment; tests run on SQLite | run the suite against a real Postgres; the migration is generated and ready |
| PostgreSQL row-level security | not implemented | write the policies and a test that a raw connection cannot cross tenants |
| Real Google Wallet publishing | needs an approved issuer account | add a card to Google Wallet on a phone |
| Real Apple Wallet signing and push | needs a paid Apple Developer certificate | install a `.pkpass` on a phone |
| Redis-backed rate limiting | not used; the limiter is in-process | run two instances behind a load balancer and confirm the limit holds |
| Background workers | excluded from the integration tests to keep them deterministic; the engine methods they call are unit tested | run the API for an hour and watch the outbox drain |
| Migrations applied | generated for Npgsql, never executed | `dotnet ef database update` against a real server |

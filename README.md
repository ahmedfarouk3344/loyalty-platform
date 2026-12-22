# Loyalty Platform — backend

A multi-tenant digital loyalty and wallet SaaS for restaurants, coffee shops, salons and gyms.
Businesses create branded loyalty cards that customers keep in Apple Wallet or Google Wallet, and
staff scan those cards from a **phone browser**. There is no native app, by design: the employee
opens a link, signs in, and the page uses the phone camera to read the QR code.

It contains two applications:

- `src/` — the .NET backend (this document covers it in detail).
- `web/` — the Next.js frontend: the public enrollment page, the staff scanner and the merchant
  dashboard. See [The web app](#the-web-app) below.

## Status

The vertical slice works and is tested: a business registers, a customer enrolls from a public
page, staff scan the card, stamps are added to an append-only ledger, a balance is read back, and a
reward is redeemed. 49 automated tests pass against a real ASP.NET Core pipeline.

What is **not** proven here is listed honestly in [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md#what-is-verified-and-what-is-not).
Short version: no PostgreSQL server, no Apple Developer certificate and no approved Google Wallet
issuer existed in the build environment, so those three paths are written but unexecuted.

## Stack

| Layer | Choice |
| --- | --- |
| Runtime | .NET 10 (ASP.NET Core) |
| Data | EF Core 10, PostgreSQL in production, SQLite in tests |
| Identity | ASP.NET Core Identity + HS256 JWT access tokens, rotating refresh tokens |
| API | REST, controllers, Swagger / OpenAPI |
| Wallets | Google Wallet (loyalty class/object + Save-to-Wallet JWT), Apple Wallet (PassKit web service) |

## Layout

```
src/
  LoyaltyPlatform.Domain          entities, enums, domain rules. No dependencies.
  LoyaltyPlatform.Application     contracts, DTOs, pure services (loyalty maths, QR tokens).
  LoyaltyPlatform.Infrastructure  EF Core, Identity, loyalty engine, wallet services, workers.
  LoyaltyPlatform.Api             controllers, middleware, Program.cs, Swagger.
tests/
  LoyaltyPlatform.UnitTests          38 tests: domain maths, QR, wallets, engine on SQLite.
  LoyaltyPlatform.IntegrationTests   11 tests: the whole API over HTTP via WebApplicationFactory.
```

Modules live as folders and namespaces inside those four projects rather than as one project each,
which keeps the build fast without losing the boundaries.

## Run it

The SDK is at `/workspace/.dotnet` on the build box (the environment is rebuilt from time to time;
reinstall with `dotnet-install.sh --channel 10.0` if `dotnet` is missing).

```bash
export PATH="$HOME/.dotnet:$PATH"
dotnet build
dotnet test

# API
export Jwt__SigningKey="$(openssl rand -base64 32)"
export Qr__SigningKey="$(openssl rand -base64 32)"
export ConnectionStrings__Default="Host=localhost;Port=5432;Database=loyalty;Username=loyalty_app;Password=..."
dotnet run --project src/LoyaltyPlatform.Api
# Swagger: http://localhost:5000/swagger
```

Without PostgreSQL, run the API against SQLite:

```bash
export Database__Provider=Sqlite
export ConnectionStrings__Default="Data Source=loyalty-dev.db"
dotnet run --project src/LoyaltyPlatform.Api
```

The schema is created by migrations for PostgreSQL:

```bash
dotnet ef database update --project src/LoyaltyPlatform.Infrastructure --startup-project src/LoyaltyPlatform.Api
```

For SQLite the tests call `EnsureCreated()` instead, because the migration was generated for the
Npgsql provider.

## Configuration

Everything comes from configuration or the environment. **No secret is in this repository.** Copy
[.env.example](.env.example) and fill the values from the secret store. ASP.NET Core maps `__` to
`:` in section paths, so `Jwt__SigningKey` is `Jwt:SigningKey`.

Two keys are mandatory and the app refuses to start without them: `Jwt:SigningKey` and
`Qr:SigningKey`, both at least 32 characters.

## API

| Area | Endpoints |
| --- | --- |
| Auth | `POST /api/auth/register-tenant`, `POST /api/auth/login`, `POST /api/auth/refresh`, `POST /api/auth/logout`, `GET /api/auth/me` |
| Business | `GET/PUT /api/business`, `GET/PUT /api/business/settings` |
| Branches | `GET/POST /api/branches`, `GET/PUT/DELETE /api/branches/{id}` |
| Employees | `GET/POST /api/employees`, `PUT /api/employees/{id}` |
| Customers | `GET/POST /api/customers`, `GET/PUT /api/customers/{id}`, `GET /api/customers/{id}/ledger` |
| Programs | `GET/POST /api/loyalty-programs`, `GET/PUT/DELETE /api/loyalty-programs/{id}`, `POST /{id}/rules`, `GET/POST /{id}/rewards` |
| Scanner | `POST /api/scanner/validate`, `/stamps`, `/points`, `/redeem`, `/lookup` |
| Public | `GET /api/public/{slug}`, `POST /api/public/{slug}/enroll` |
| Wallet | `GET /api/wallet/google/save-url`, `GET /api/wallet/apple/pass/{cardId}`, `GET /api/wallet/passes`, Apple PassKit web service under `/api/wallet/apple/v1/...` |
| Admin | `GET /api/admin/tenants` (platform operators only, from `Platform:AdminEmails`) |
| Ops | `GET /health`, `/swagger` |

All business endpoints are JWT-authenticated and permission-checked. The tenant comes from the
token, never from the request.

## The web app

`web/` is a Next.js (App Router) application in TypeScript with Tailwind CSS. Arabic is the default
language and English is one click away; the document switches between RTL and LTR with the locale.

```bash
cd web
cp .env.example .env.local     # set NEXT_PUBLIC_API_BASE_URL
npm install
npm run dev                    # http://localhost:3000
npm run build && npm run lint  # what CI should run
```

| Route | What it is |
| --- | --- |
| `/join/[slug]` | Public customer enrollment for one business, resolved from the slug. Branding, a minimal form with privacy consent, then the card and an "Add to Google Wallet" button. The Apple button only appears when the API actually returns a pass URL; otherwise the page shows the web card and says Apple Wallet is not available yet. |
| `/staff/scan` | The staff scanner. Rear camera through `MediaDevices`, ZXing decoding with a native `BarcodeDetector` fallback, a clear permission-denied state, manual card-number entry, validate-then-act, and loading/success/failure states. |
| `/login` | Merchant sign-in. |
| `/dashboard` | Overview, customers with their ledger, and business profile and branding. |
| `/admin` | Platform operator area listing tenants. |

Two rules the frontend follows:

- **The UI never decides a balance.** Every stamp, point and redemption is a request; the number on
  screen is always the number the API returned. Duplicate scans are refused in the UI as well, but
  the server's single-use QR nonce is what actually prevents them.
- **No secrets in the browser.** Only `NEXT_PUBLIC_` values are compiled in. The only credential the
  browser holds is the signed-in user's own access token.

Known limitation, stated plainly: the access and refresh tokens are kept in `localStorage`. That is
the simple choice for a first version and it is readable by any script that manages to run on the
page. Before this is sold, move the refresh token to an httpOnly cookie with a server-side route
handler, which the current API shape already supports.

### CORS

The API allows the origins in `Cors:AllowedOrigins` (default `http://localhost:3000`). Set it to the
deployed frontend origin.

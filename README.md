# Loyalty Platform — backend

A multi-tenant digital loyalty and wallet SaaS for restaurants, coffee shops, salons and gyms.
Businesses create branded loyalty cards that customers keep in Apple Wallet or Google Wallet, and
staff scan those cards from a **phone browser**. There is no native app, by design: the employee
opens a link, signs in, and the page uses the phone camera to read the QR code.

This repository is the **backend only**. The Next.js frontends are a separate deliverable.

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
| Ops | `GET /health`, `/swagger` |

All business endpoints are JWT-authenticated and permission-checked. The tenant comes from the
token, never from the request.

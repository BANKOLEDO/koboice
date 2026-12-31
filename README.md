# Koboice

A multi-tenant invoicing API on .NET 8, PostgreSQL (Neon) and EF Core.

## Layout

```
Koboice.sln
src/
  Koboice.Domain/          Money, Invoice, InvoiceLine — no framework references
  Koboice.Infrastructure/  KoboiceDbContext, EF Core mappings
  Koboice.Api/             Minimal API endpoints, JWT auth, Scalar docs
tests/
  Koboice.Tests/           xUnit tests for the domain
```

## Run locally

No secrets live in this repo. Set them in your shell or with `dotnet user-secrets`:

```bash
dotnet user-secrets init --project src/Koboice.Api
dotnet user-secrets set "ConnectionStrings:Koboice" "Host=<your-neon-host>;Database=<db>;Username=<user>;Password=<password>;SSL Mode=Require" --project src/Koboice.Api
dotnet user-secrets set "Jwt:Key" "$(openssl rand -base64 48)" --project src/Koboice.Api
dotnet user-secrets set "Jwt:Issuer" "koboice" --project src/Koboice.Api
dotnet user-secrets set "Jwt:Audience" "koboice-api" --project src/Koboice.Api
dotnet run --project src/Koboice.Api
```

The app refuses to start if the connection string is missing or the signing key is
under 32 bytes — it will not fall back to a default.

API docs at `/scalar`, health at `/health`.

## Migrations

```bash
dotnet ef migrations add Initial --project src/Koboice.Infrastructure --startup-project src/Koboice.Api
dotnet ef database update --project src/Koboice.Infrastructure --startup-project src/Koboice.Api
```

## Design notes

- **Money is `long` minor units.** No floats anywhere near a price.
- **Tenant scoping is enforced in every query** — the `tenant_id` claim is read per
  request and applied in the `Where` clause.
- **Neon scales to zero**, so the Npgsql provider is configured with
  `EnableRetryOnFailure`. A cold start retries instead of returning a 500.
- **Optimistic concurrency** on `Invoice.Version` stops two concurrent payments
  from both succeeding.
- **Domain guards** (`Issue`, `MarkPaid`, `Void`) throw on invalid transitions;
  the API maps those to `409 Conflict`.

## Status

Not yet compiled. Build locally with `dotnet build` before trusting it.

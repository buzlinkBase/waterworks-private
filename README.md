# Water Works

Water billing product on the One Punch platform. A location is the platform's company (tenant); one shared database serves every location (TenantId on every table). Scope and build order are in `docs/water-works-plan.md`.

```
api/   .NET 9 solution (Domain, Infrastructure, Core, Api, Tests)
web/   React 19 + Vite + antd (port 5175), using @onepunch/core and @onepunch/ui from the platform
docs/  the plan
```

## Run locally
1. Infra (MySQL 3315, Redis, RabbitMQ) and the platform APIs (Auth, Tenant, Notification) must be running, as for HRIS.
2. API settings: copy `api/WaterWorks.Api/appsettings.Development.example.json` to `appsettings.Development.json` and fill in the passwords (it is git-ignored). Create the database once: `CREATE DATABASE waterworks;`
3. API: `dotnet run --project api/WaterWorks.Api` (http://localhost:5085, `/health`). In Development it applies migrations on start.
4. Web: `cd web && cp .env.example .env && pnpm install && pnpm dev` (http://localhost:5175). Sign-in, company choice, users and roles are the Admin app's pages (5174).
5. Switch the product on for an account: in the console, override `waterworks.core` = true (or put the account on a plan that includes it).

## Tests and checks
- API: `dotnet test api/WaterWorks.slnx` (in-memory database). To also run the real-MySQL test, set `WATERWORKS_TEST_MYSQL` to a server connection string without a database, e.g. `server=127.0.0.1;port=3315;user=root;pwd=...`; it creates and drops its own database.
- Web: `cd web && pnpm typecheck && pnpm test:run && pnpm build`
- New migration: `cd api/WaterWorks.Infrastructure && dotnet ef migrations add <Name> --output-dir Migrations`

## Platform libraries
The API builds against the TenantStore shared libraries. In production they come from a git submodule at `api/tenantstore` (as in hrms-api). Until the Water Works registration is pushed to that repo, `api/Directory.Build.props` falls back to the local checkout at `../../../hris/api/tenant`; override with `-p:TenantStoreDir=...` or `api/Directory.Build.local.props`.
The web app links the platform packages with `file:../../../platform/packages/*`.

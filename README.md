# Water Works

Water billing product on the One Punch platform. A location is the platform's company (tenant); one shared database serves every location (TenantId on every table). Scope and build order are in `docs/water-works-plan.md`.

```
api/   .NET 9 solution (Domain, Infrastructure, Core, Api, Tests)
web/   React 19 + Vite + antd (port 5175), using @onepunch/core and @onepunch/ui from the platform
docs/  the plan
```

## Run locally
1. Infra (MySQL 3315, Redis, RabbitMQ) and the platform APIs (Auth, Tenant, Notification) must be running, as for HRIS.
2. API settings: `api/WaterWorks.Api/appsettings.Development.json` is kept in git, so its values are not lost; change them there if yours differ. Keep the repository private, and never put production passwords in it. Create the database once: `CREATE DATABASE waterworks;`
3. API: `dotnet run --project api/WaterWorks.Api` (http://localhost:5085, `/health`, API docs at `/swagger`). In Development it applies migrations on start.
4. Web: `cd web && cp .env.example .env && pnpm install && pnpm dev` (http://localhost:5175). Sign-in, company choice, users and roles are the Admin app's pages (5174).
5. Switch the product on for an account: in the console, override `waterworks.core` = true (or put the account on a plan that includes it).

Approval emails, and the starting data of new companies, need `RabbitMqSettings:Uri` in the API settings (see the example file). Without it no email is sent and a location is set up on its first request instead. Approver names and roles come from TenantApi, so `ApiServices:TenantServiceApiKey` must be set.

### Starting data of a new company
`LocationSetupService` generates it (E-VAT, settings, classifications, fee types, number series, payment channels). It runs on its own when Tenant Service says so:
- `TenantCreationCompleted` with `waterworks` among its products: a company created with Water Works (`TenantInitConfigWorker`).
- `SubscriptionChanged`, for each of the account's companies whose plan now has `waterworks.core` (`SubscriptionChangedWorker`).

A location nobody set up, because it is older than these workers or its message never arrived, gets it on its first request, from any page (`LocationReadyFilter`).

When a release adds defaults (`SeedDefaults.Version`), the API gives them to the locations already set up when it starts (`LocationCatchUpWorker`).

Running it again adds only what is missing. If it fails, the message is retried, and the button in the app stays as the way to try again.

## Tests and checks
- API: `dotnet test api/WaterWorks.slnx` (in-memory database). To also run the real-MySQL test, set `WATERWORKS_TEST_MYSQL` to a server connection string without a database, e.g. `server=127.0.0.1;port=3315;user=root;pwd=...`; it creates and drops its own database.
- Web: `cd web && pnpm typecheck && pnpm test:run && pnpm build`
- New migration: `cd api/WaterWorks.Infrastructure && dotnet ef migrations add <Name> --output-dir Migrations`

## Deployment
API: a push to `main` that touches `api/` runs `.github/workflows/deploy.yml`, which builds `jhoncee2018/waterworks-api`, pushes it to Docker Hub and restarts it on the Droplet (as hrms-api does). It can also be run by hand from the Actions tab. The web app is deployed by Vercel.

One-time setup:
1. Repository secrets: `GH_PAT` (must read TenantStore and the platform repo), `DOCKERHUB_USERNAME`, `DOCKERHUB_TOKEN`, `DIGITALOCEAN_DROPLET_IP`, `DIGITALOCEAN_DROPLET_USERNAME`, `DIGITALOCEAN_SSH_PRIVATE_KEY`.
2. On the Droplet: `~/waterworks-api/` with `api/docker-compose.yml` and a `.env` filled in from `api/.env.example`.
3. MySQL: a `waterworks` database and a user with rights on it.
4. An HTTPS reverse proxy to port 8090 (Vercel pages cannot call a plain http API), and that address as the web app's API URL in Vercel.

### Releasing approval workflows
1. Deploy TenantApi first (it serves the member list).
2. Add `RabbitMqSettings__Uri` to the Droplet's `.env`.
3. Deploy the API: the `ApprovalWorkflows` migration runs on start and turns each second-approval amount into a two-step memo workflow.
4. Deploy the web app.

## Platform libraries
The API builds against the TenantStore shared libraries, from the git submodule at `api/tenantstore` (as in hrms-api): run `git submodule update --init` after cloning. Without it, `api/Directory.Build.props` falls back to the local checkout at `../../../hris/api/tenant`; override with `-p:TenantStoreDir=...` or `api/Directory.Build.local.props`.
The web app links the platform packages with `file:../../../platform/packages/*`.

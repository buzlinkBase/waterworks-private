# Water Works

Water billing product on the One Punch platform. See the saved plan for scope and build order.

```
api/   .NET 9 solution (Domain, Infrastructure, Core, Api, Tests)
web/   React 19 + Vite + antd (port 5175)
```

## Run
- API: `dotnet run --project api/WaterWorks.Api` (http://localhost:5085, `/health`)
- Tests: `dotnet test api/WaterWorks.slnx`
- Web: `cd web && pnpm install && pnpm dev` (http://localhost:5175)
- Infra: `docker compose up -d`

## Not yet wired (on hold for the HRIS shell refactor)
`api/tenantstore` submodule, `@onepunch/core` / `@onepunch/ui`, product registration.

# Water Works System: consolidated plan (v2)

Phase 1 (product registration, section 4) implemented 2026-12-18, uncommitted: tenant repo branch `waterworks-product`, platform working tree on `dev`. Phase 2 (API skeleton, location setup, web shell) implemented 2026-12-18, uncommitted, in WaterWorks. Phase 3 (structure, master data, consumers, meters, import with opening balances) implemented 2026-12-18, uncommitted. Phase 4 (rates, billing periods and schedules, readings) implemented 2026-12-18, uncommitted. Also fixed a token-library version clash that made the API refuse every token (pinned to 8.5.0, with a real-token regression test). Phase 5 (bill run, proof list, ledger posting, bill PDF, cycle board, bills-issued count) implemented 2026-12-18, uncommitted. Everything after Phase 5 is not started. Revised 2026-12-18. Consolidates the plan of 2026-12-14 with `specs and requirements` (107 items) and a review of the third-party reference app (`OtherWaterWorks\inab_waterworks`, PHP). Still on hold until the HRIS refactor to the platform shell is complete.

## 1. Decisions (settled)
- **Location = tenant = company.** **One shared MySQL database for every location**, the way HRIS runs by default: every tenant-owned table carries `TenantId` and a global query filter confines each query to the caller's location (section 6a). Locations are created through the platform's company flow. Screens and documents say "location". Org-unit branches are not locations. This replaces the spec's "physically separate database per location" (REQ-ORG-3, REQ-PLT-1, 3b); isolation is enforced in code and tests instead.
- **Platform split.** The Admin app owns sign-in, company (location) creation, users, roles, subscription and company details. Water Works owns barangay, zone, route and all water billing.
- **Stack.** React 19 + Vite + antd v6 with `@onepunch/core` and `@onepunch/ui`; .NET API on TenantStore (JwtBearer, `RequirePermission`, tenant query filters, `Onepunch.AuditEngine`, QuestPDF, ClosedXML). Next.js rejected: the shared packages read `import.meta.env.VITE_*`.
- **Account level.** The spec wants an Account above locations. The console already works per owner account, so Account = that owner account, and any new `Account` record belongs to the platform, not Water Works. Slice 1 serves location users only; account switching, cross-location dashboards and the reporting store come later. Confirm with the platform owner on resume.

## 1a. Project references (checked 2026-12-18, `C:\Users\jhonc\Desktop\projects`)
| Project | What it is | State | Use for Water Works |
|---|---|---|---|
| `platform` | pnpm workspace: `packages/core`, `packages/ui`, `apps/admin` (port 5174). Rules in `CLAUDE.md`: no product code, kebab-case, no inline `style`, source shipped as TypeScript | branch `dev`, 22 staged uncommitted files (products, entitlement keys, app switcher, subscription) | Dependency of the web app. Add the product entry. Copy `apps/admin/vite.config.ts` `optimizeDeps`. Screens say "location" (the platform says "company") |
| `hris\api\tenant` | TenantStore: AuthApi, TenantApi, NotificationApi, `Shared\Onepunch.Common.Lib` and `Common.Web` | not a git repo at `hris\api` | Product registration (Step 1). `RequireProductAttribute`, permission catalog seeding, entitlements |
| `hris\api\hrms-api` | HRIS API with `tenantstore` copy, `MigrationHrms` job, `Hrms.Core` (approvals, billing numbers, receivables, QuestPDF) | not a git repo at `hris\api` | Startup, `TenantQueryFilters`, `TenantScope`, audit and document patterns to copy (see 6a) |
| `hris\ui` | HRIS web app, branch `shellx`, 15 uncommitted files. `CLAUDE.md`, `DEPLOYMENT.md`, `roadmap.md`, `auth.spec.md` | refactor in progress | Web conventions, help content, deployment steps. Read `auth.spec.md` before the sign-in work |
| `console` | Next.js operator console (BFF with encrypted cookie, port 3200), branch `shell` | has its own plan commit | Later: add Water Works plans, entitlements, per-bill usage and storage (REQ-CON-*) |
| `client-portal` | Not used (separate consumer dashboard project later) | | None |

The shell refactor is therefore not finished: `platform` and `hris\ui` have uncommitted work, and the Water Works product does not exist in any of them yet (`waterworks` appears nowhere in code). The hold stays.

## 2. What the reference app teaches (adopt, or avoid)
| Reference does | Our version |
|---|---|
| Whole-usage-bracket tariff in live use (0 to 10 m³ flat minimum; 11 to 20, 21 to 30, 31+ at usage × bracket rate). Older progressive code is commented out. | Both methods, per rate set, chosen by the client. Generic tiers, not four fixed columns. Minimum = fixed amount with included volume. |
| Bill amount computed in browser JavaScript and posted as a number. | Computed only on the server, one pure function. The browser asks for a preview. |
| Schedule per zone: reading, due, penalty and disconnection dates, reader, `penalty_generated`. | `ReadingSchedule` per period and zone (or route), with reader and all four dates. |
| One flat penalty amount, generated on the penalty date; skips disconnected consumers and `penalty_exception`. | `PenaltyRule` (grace, flat or percent, cap, exemptions), generated by an idempotent job, one ledger entry per consumer and period. |
| Senior and PWD flags (with expiry), advance, arrears split `curr_yr` and `prev_yr`. | Flags are enrollments with valid-from and valid-to. Arrears are dated opening ledger entries, so aging works from day one. |
| Application and consumer are one record. | Keep `ServiceApplication` separate; activation creates the Consumer. Import maps a legacy record to both. |
| Zone plus Book, barangay only a field on the consumer. | Barangay, Zone, Route. Ask the client whether "book" is a route. |
| Per-user OR numbers, per-user transaction-date limits, per-user module restrictions. | OR series per cashier session, backdating by permission within an open day, permissions from the platform catalog. |
| Channels and partner collection reports (Bayad Center, M Lhuillier), manual payment, ledger bypass. | Payment channel as data. Gateway upload later. No bypass: corrections go through memos and reversals. |
| Reports in use: aging, delinquent, ending balance, monthly billing by zone and date, collection and daily collector, consumption pattern, unread meters, disconnection lists. | Treat as the minimum report set (M9.1 to M9.3). |
| Accounting, loans and collateral modules inside the same app. | Out of scope. |

## 3. Scope
**Slice 1 (first end-to-end):** structure, consumers, meters, rates, schedules, manual readings, bill run, proof list, ledger, bill PDF, simple cashiering, import of master data and opening balances, bills-issued counter.

**Slice 2 (rest of Phase 1):** consumer flags and discount enrollment (M2.6, M2.12), penalties (M4.5), discounts (M4.4), surcharges and add-ons (M4.15, M4.16), adjustments and credit/debit memos (M4.8, M6.11), approvals with reminders (M1.7, M1.15), service applications and fees (M2.2, M2.3), change requests (M2.5), disconnection and reconnection (M2.8), soft delete and merge (M2.10), flat-rate billing (M4.17), attachments (M1.10), period locking with backdating rules (M1.8), setup checklist (M1.17), operational reports (M9.1).

**Later:** Phase 2 onward (mobile reading, gateway upload, aging and delinquency, dunning, work orders, dashboards, map, regulatory reports, reporting store, console items, full migration).

## 4. Step 1. Register the product (branches only, nothing pushed without approval)
`hris\api\tenant\Services` (paths checked 2026-12-18): in `Shared\Onepunch.Common.Lib`, add `PermissionProducts.WaterWorks = "waterworks"` (codes become `waterworks:Feature:Action`; only HRMS codes are unprefixed) and `EntitlementKeys.WaterWorksCore = "waterworks.core"`, in `SeparateSystems` (like `ProcurementCore`, `AccountingCore`, `PatrolApp`: off in every plan, switched on per account by plan or override), in `ForProduct`, and in `EntitlementCatalog`. In `TenantApi\TenantStoreApi.Core\Services`, add `WaterWorksPermissionCatalog : IPermissionCatalogProvider` (copy the shape of `HrmsPermissionCatalog.cs`), registered in `Extensions\LibServicesRegistrations.cs` (line 31 area), with a test beside `PermissionCatalogProductTests.cs`. A separate system does not give Admin its permissions unless listed in `RoleGrants`; the Owner gets all. **Decision made while building: Water Works lists no Admin grant** (an existing test and the Client Portal rule say an HRMS admin must not gain a new product by default); the Owner grants it from the Roles screen. CORS for `http://localhost:5175` in Auth, Tenant and Notification APIs.

**Not used:** the Client Portal product (`clientportal`, `RoleAudience.Client`, `ClientEntity`, `client-portal` audience). Water Works has no client roles or client-side permissions. The consumer dashboard will be a separate project later, so keep consumer data behind Water Works permissions only, and do not model consumers as platform memberships.

Permission features: Structure, Consumers, Meters, Rates, Periods, Readings, Billing, Payments, Adjustments, Reports, Settings. Roles: Location Manager, Billing Officer, Meter Reader, Cashier, Technician; `Admin` in `RoleGrants`. Seed the spec's role matrix (section 3 of specs.md); the Cashier gets 403 on a bill run.

`platform\packages\core\src`: `products/products.ts` today lists admin, hris, accounting and procurement (`ProductKey` union). Add `waterworks` (`VITE_PRODUCT_URL_WATERWORKS`, feature `WATERWORKS_CORE`) after the other entries, and the key in `constants/entitlement-keys.const.ts` (kept in sync with the C# keys). Add a changeset and the URL to the Admin app env. This also lets sign-in return to Water Works and shows it in the app switcher.

Platform gaps to raise (not ours to build): two-factor login for office users, password minimum above 6, device-bound refresh tokens, notification delivery log and per-location sender (REQ-PLT-4 to 8). None blocks slice 1.

## 5. Step 2. API and location setup
- Copy the startup and auth pattern from `hrms-api`. `RequireProductAttribute("waterworks")` as a global filter. One connection (`WaterWorksConnection`); no per-tenant connection lookup, `ConnectionStringStore` entry or `SchemaVersion`. A small middleware only puts the token's tenant into `ITenantProvider`.
- **Set up this location**, on demand: Owner opens Water Works and confirms. A background job seeds that location's rows (profile, settings, classifications, number series, payment channels, checklist) in one idempotent transaction, shows progress, and is retryable. No database is created, so it is fast. Migrations run once for everyone. Also handle the platform's tenant-created event and company purge event (HRIS: `TenantCreatedWorker`, `PurgeCompanyDataWorker`, `CompanyDataPurgeService`), so a deleted company's rows are removed.
- **Seeds:** classifications, number series (account, OR, bill), default payment channels, location settings, a draft rate set from the client's tariff, and the setup checklist.
- Consume `CompanyDetailsChanged` (queue prefix `waterworks-`) for a read copy used on printed documents.
- **Settings as data** (`LocationSettings`): photo on/off, penalty and grace, backdating limit, estimation limit, notice days, no-disconnect days, senior discount rate, allocation order, account number format. Nothing regulatory is hard-coded (REQ-NEW-13).
- **Background jobs** with progress, retry and idempotency keys for bill run, import and batch PDF.

## 6a. Tenancy, copied from HRIS (`hrms.Infrastructure`)
- **Base entity:** `BaseEntity : IEntityTenant, ITimeStamp` with `TenantId`, `CreatedAt`, `UpdatedAt`, `DeletedAt` (soft delete), as in `hrms.Domain\Entities\BaseEntity.cs`. Every Water Works table inherits it, including child rows such as `BillLine`, `RateTier`, `PaymentAllocation` and `LedgerEntry`.
- **Context:** `WaterWorksContext : DbContext, ICurrentTenantContext` with `CurrentTenantId` from `ITenantProvider`, and `modelBuilder.ApplyTenantAndDateFilters(this)`. The filter reads the tenant per query (one model for all tenants, no per-tenant model cache). Copy `TenantQueryFilters.cs`, dropping the confidential-employee part.
- **Indexes:** every entity gets an index on `(TenantId, DeletedAt)`, as HRIS does. Unique rules always include `TenantId`: account no, OR no per series, one reading and one bill per consumer and period, number series, barangay and zone names.
- **Stamping:** `TenantId` is set on insert by the shared repository base (BuzlinkRepository in HRIS). Confirm the exact hook on resume and add a test that an insert without a tenant fails.
- **Empty tenant = no filter** in HRIS (background jobs, design time). Keep that only for jobs; every background job must set the tenant explicitly. Never run raw SQL without `TenantId`.
- **Cross-location reads** only through a `TenantScope.IgnoringTenants(ids)` style helper that names the locations (read-only, no tracking). This also settles the account-level reporting question: account dashboards can query the same database for the account's locations, so no reporting store is needed in the first version.
- **Deployment switch:** HRIS can go dedicated per tenant with `Hris:DedicatedDatabase`. Keep the same flag, off, so a very large client could be moved later without code changes.
- **Consequences to handle:** one backup covers all locations, so per-location export (M12.7) and restore are built as export jobs by `TenantId`; per-location storage use (REQ-CON-8) is measured by `TenantId` counts and file prefixes; a missing filter would leak data, so isolation tests are mandatory (section 11).

## 6. Step 3. Domain (every table carries `TenantId`)
| Area | Entities |
|---|---|
| Setup | LocationProfile, LocationSettings, Barangay, Zone, Route (sequence), Classification, MeterBrand, ChargeType, PaymentChannel, NumberSeries |
| Consumers | Consumer (account no, name, address, contact, barangay, zone, route, sequence, classification, status, care-of, coordinates, flat-rate flag, penalty-exempt), ConsumerFlag/Enrollment (type, valid from and to, status), Meter, MeterAssignment (initial reading) |
| Rates | RateSet (scope location, barangay, zone, route or consumer; effective dates; method), RateTier (classification, meter size, from, to, rate, fixed) |
| Cycle | BillingPeriod (month), ReadingSchedule (period, zone or route, reader, reading window, bill, due, penalty and disconnection dates), Reading (source, `ClientUuid`, taken at, lat, lng, status), Bill, BillLine, BillRun |
| Money | LedgerEntry (append-only; kinds opening, bill, payment, penalty, adjustment, reversal), Payment, PaymentAllocation, ReceiptSeries, CashSession |
| Counting | BillsIssued (location, month), derived from posted bills and published for the console |

Rules: `decimal` money, line-level away-from-zero rounding, `DateOnly`, one reading and one bill per consumer and period, unique OR per series. Balances come from the ledger; bill settlement (unpaid, partial, paid, overpaid) is derived from allocations. Posted bills and ledger rows are never edited or deleted. `ClientUuid` and `Source` are on the reading from day one so the mobile app later needs no schema change.

## 7. Step 4. Billing, readings, cashiering
- **Rate resolution:** consumer, route, zone, barangay, location, by effective date. The bill stores the rate set.
- **Computation:** a pure chain of steps (consumption, water charge, other charges, surcharges, discounts, advance incentive, arrears and penalties, totals). Each amount is a `BillLine`, so every bill is explainable line by line (REQ-BIL-1). Later charges are added as steps. No VAT.
- **Readings:** manual and batch entry by route in sequence order, opening readings, anomaly flags (below previous, zero, far above the consumer's average), approve or reject, unread reasons.
- **Bill run:** generate (repeatable until release), proof list with exceptions, post (writes ledger, locks), print. Background job, idempotent per consumer and period.
- **Cashiering:** session, cash or check, oldest bill first (configurable), excess as advance credit, OR series, reversal as an opposite entry with permission, close with expected against counted cash. Idempotency key on every posting (REQ-PAY-2).
- **Documents:** QuestPDF for bill, OR, proof list, batch bills in route order; ClosedXML for exports.

## 8. Step 5. Web, built for the people using it
- Product app like HRIS: `file:` dependencies, `optimizeDeps` from `platform/apps/admin`, `registerServices({ waterworks })`, sign-in through `authPageUrl`, `useTenantHub`, app switcher, subscription and write gates. HRIS conventions (kebab-case, TanStack Router and Query, React Hook Form with Zod).
- **Layout, styling and branding come from Admin, not from us** (section 8a). No Water Works theme, shell, sign-in page or settings screens.
- **Billing cycle board:** the home page for a billing officer. One row per zone for the period: schedule set, readings read of total, anomalies, proof exceptions, posted, printed, collected percent. Each cell opens the filtered list. This replaces hunting through separate pages.
- **Reading entry grid:** per route in sequence order, previous reading and average shown, keyboard-only (Enter moves on), autosave, live usage and bill preview, anomalies flagged inline.
- **Bill explain panel:** every line with its tier and rate, side by side with last month's bill. Fewer disputes and easier training.
- **Consumer 360:** details, meter, readings, bills, payments, ledger, flags, with quick actions.
- **Cashier screen:** one search box (account no, name, meter no), open bills, tender, allocation preview, receipt print, running session total.
- **Role-based home:** each role lands on its own tasks (reader: routes; cashier: counter; manager: approvals and exceptions).
- **Setup checklist and import wizard:** a new location sees what is left (branding, structure, rates, schedule, users). Import of consumers, meters, readings and opening balances validates first, shows a preview, and returns an error file.
- Features: location setup, structure, setup (classifications, charges, rates, schedules, branding), consumers, meters, readings, billing, cashiering, reports.

## 8a. Shell, styling, branding, auth: use what exists (checked in `platform\packages` and `apps\admin`)
**Layout and styling**
- Frame: `AppShell` from `@onepunch/ui/app-shell/app-shell` (company badge, side menu, header, breadcrumbs, user chip, collapse and mobile drawer). Pass `appSubtitle` ("Water billing"), `appName`, our menu, crumbs and header actions. Header actions as in Admin's `main-layout.tsx`: context help, `AppSwitcher`, `CompanySwitcher`, `ThemeToggle`.
- Banners as in Admin: `ConnectionStatusBanner`, `SubscriptionBanner`, `StorageBanner`, `ImpersonationBanner`, `PlanRestrictionModal`, `TermsAcceptanceGate`.
- Theme: `buildAntdTheme(palette, isDark)` from `@onepunch/ui/theme/antd-theme` and the shared `styles/one-punch.css`. No custom colors, fonts or radii. Use the shared `Button` (not antd's), `PermissionGate`, `WriteGate`, `ResponsiveTable`, `FilterPanel`, `MobileRangePicker`, `ImageUpload`, `StatusTag`, `AppEmpty`, `ConfirmAction`.
- Menu: a `navigation.ts` like Admin's (`ADMIN_NAV`, `canSeeNavItem`, `findNavGroup`), hidden by permission.
- Rules from `platform\CLAUDE.md`: kebab-case names, no inline `style`, tests beside code, `pnpm typecheck`, `lint` and `format:check` pass. Text says "location" in place of the platform's "company".

**Branding and company settings (set once in Admin, applied here)**
- Mount `useApplyCompanyBrand()` in the signed-in layout. The company's brand color, badge short name and light/dark mode then follow the Admin setting, including the cached paint on a company switch and the `withBrandHandoff` link from Admin.
- Use `useCompanyDetails()` / `CompanyDetails` for what Admin already holds: name, short and registered name, address, contact, website, time zone, currency, TIN, permit numbers. Bills, receipts and reports print these. Do not make a second copy of them or a second edit screen. Time zone and currency from Admin drive all dates and amounts.
- Not in Admin today: a company logo, bill header and footer text, signatories, receipt layout. These are Water Works location settings (M1.13), edited in Water Works, and change nothing in Admin. Ask on resume whether Admin gains a logo field so the bill can reuse it.

**Auth, authorization, permissions: existing, unchanged**
- Sign-in, sign-out, token refresh, company switching, invitations, password rules and two-factor all stay in Admin and the Auth API. Water Works has no login or user screens. Session handling is `@onepunch/core/auth/*` (per-tab session, `authStorage`, `useAuthUser`, `useHasPermission`); never read `auth_*` storage keys directly.
- Permissions are catalog codes carried in the JWT (`waterworks:Feature:Action`). The UI hides with `RequirePermission` and `PermissionGate`; the API enforces with `[RequirePermission("waterworks:...")]` and `RequireProductAttribute("waterworks")`. Hiding is cosmetic only.
- Roles are managed on Admin's Roles screen from the seeded system roles. Water Works only registers the catalog and role grants (Step 1). No Water Works role tables.
- Subscription and entitlement checks (locked, read-only, plan-required) use the platform's `useSubscriptionState` and the write gate, never a plan name.
- Real-time access changes through `useTenantHub` (a role change re-mints the token).

## 9. Build for our side
- One pure pricing function, tested step by step, plus golden tests: reference formulas first, then the client's real bills from the parallel run.
- Idempotency everywhere: reading `ClientUuid`, bill per consumer and period, payment key, file hash.
- Number-series service shared by account, OR, memo and bill numbers (typed number accepted if free; series moves past it).
- Rules and charges are data; modules gated by entitlements, never by plan name. Unfinished features hidden, not half-built.
- Seed and load tooling: a generator for several test locations of 8,000 consumers each in the one database, to measure the bill run and check that `TenantId` indexes hold up (target to confirm with the client).
- Bills-issued count per location and month recorded from slice 1, since Option 2 charges on it (REQ-CON-9, 15).
- Audit through the shared engine on money, rates, readings, master data and permission changes.

## 10. Build order
1. Product registration and tests.
2. API skeleton, location setup, web shell with sign-in and location switch.
3. Structure, master data, consumers, meters, import tooling with opening balances.
4. Rates, schedules, readings.
5. Bill run, proof list, ledger, bill PDF, cycle board.
6. Cashiering.
7. Slice 2, in the order: flags and discounts, penalties, adjustments and memos, approvals, applications and fees, disconnection, then the remaining Phase 1 items.

## 11. Verification
- **Unit and golden:** both tariff methods at tier edges (0, 10, 11, 20, 21, 31), rate precedence and dates, rounding, oldest-first and excess, reversal, double-run and double-post safety, penalty idempotency, import validation.
- **Platform:** TenantStore and `platform` tests stay green, plus catalog and entitlement tests.
- **Isolation and access:** a test over every entity set proves each query returns only the caller's `TenantId` (a new entity without the filter fails the test); an insert without a tenant fails; two locations cannot see each other's data through lists, reports, exports or PDFs; Cashier gets 403 on a bill run; a company without `waterworks.core` gets "plan-required".
- **End to end:** containers (MySQL 3315, Redis, RabbitMQ), Auth, Tenant and Notification APIs, Admin app, Water Works API and web; `hrms-api` running for company provisioning. Sign in, create location, set up Water Works, structure, rate, schedule, consumer, meter, readings, run and post bills, PDF, partial then full payment, ledger and cash close.

## 12. Open points
- From the client: tariff method and tiers, meter-size pricing, computation order, account number format, due date and penalty rules, whether "book" is a route, the client's current data source for migration, pilot location.
- Plans do not yet include Water Works or a location limit; in development it is switched on by override.
- Account level: with one shared database, cross-location reports are one query over the account's locations. Only the Account grouping (owner account) is left to confirm with the platform owner.
- The client's contract wording "physically separate data" (REQ-ORG-3) no longer holds. Check the proposal text and tell the client it is logical separation, or keep the `DedicatedDatabase` switch available for a client who insists.
- Bill run time target, recovery targets, retention periods: confirm in Phase 0.

## 13. Phase 1 as built (2026-12-18)
- `hris\api\tenant` branch `waterworks-product`: `PermissionProducts.WaterWorks`, `EntitlementKeys.WaterWorksCore` (SeparateSystems, ForProduct, EntitlementCatalog), `WaterWorksPermissionCatalog` (15 features, 5 roles) registered, CORS for `http://localhost:5175` in Auth, Tenant and Notification APIs, seed row in `PlanConfig` and EF migration `20261218064436_waterworks_product` (3 inserts, not yet applied to any database), tests `WaterWorksPermissionCatalogTests`, updated `RequireProductTests` and `PlanSeedTests`.
- `platform` working tree: `waterworks` in `products.ts`, `WATERWORKS_CORE` key, env type and `.env.example` URL (port 5175), labels, app-switcher icon, a product test, changeset `.changeset/water-works-product.md`.
- Checks: tenant tests 1509 passed, 1 failed (`PermissionLookupTests.AnAnswerWithoutAList_IsAFailedLookup_NotAnEmptySet`, fails on the untouched HEAD too); platform typecheck, lint and 397 tests pass.
- To do before it is live: apply the migration to the Tenant database (add a Release log entry in `hris\ui\DEPLOYMENT.md`), commit and publish the platform packages, switch `waterworks.core` on for a test account by override.

## 14. Phase 2 as built (2026-12-18)
**API** (`WaterWorks\api`): `BaseEntity` (TenantId, soft delete) and the HRIS tenant query filter (`TenantQueryFilters`, `TenantScope`, `ApplyTenantInterceptor`, `SoftDeleteInterceptor` from BuzlinkRepository 1.3.7); `WaterWorksContext` on one MySQL database `waterworks` (3315); tables LocationProfile, LocationSetting, Classification, NumberSeries, PaymentChannel plus the audit-engine table, migration `Initial` (applied to the local database); `LocationSetupService` (idempotent, catch-up by seed version, takes over a stale run, keeps edits); `GET /api/v1/location/status` (any member of a location with Water Works) and `POST /api/v1/location/setup` (`waterworks:Location Settings:Edit`); JWKS auth, tenant permission lookup, `RequireProduct(waterworks)` as a global filter, subscription read-only/locked middleware, the platform response envelope, CORS for 5173-5175 from config. Config: `appsettings.Development.json` is git-ignored, `appsettings.Development.example.json` is committed.
**Web** (`WaterWorks\web`): `@onepunch/core` and `@onepunch/ui` linked with `file:`, shared `AppShell`, theme, brand (`useApplyCompanyBrand`), app switcher, company switcher, banners; sign-in and company choice hand over to Admin (`ensureSignedIn`), billing/security/help paths hand over to Admin; Home page shows the setup card (start, progress, failure with retry, "ask the owner") or the ready state; menu with permission filtering.
**Checks:** API 14 tests (tenant isolation over every entity, stamping, soft delete, cross-location helper, setup idempotency, catch-up, stale run, refused without a location); web typecheck, 12 tests, production build; API answers /health 200, 401 without or with a bad token, CORS allows 5175.
**Differences from the plan:** (1) setup runs in the request, not a background job: with no database to create it takes milliseconds, and each step still records progress so a refresh shows it; (2) the platform libraries are referenced from the local TenantStore checkout until the Phase 1 branch is pushed, then switch to the `api/tenantstore` submodule; (3) audit events are written to the local audit table only; forwarding to the Admin audit trail needs the message bus and comes with the first money entities; (4) no context help yet; (5) number-series service (taking the next number) is not built, only its table and seed.
**Not verified:** a signed-in request end to end (needs a real token from the running Auth API) and a click-through in the browser. Do both with an account that has `waterworks.core`.

## 15. Phase 3 as built (2026-12-18)
**Domain and database** (migration `Registry`, applied locally): Barangay, Zone, Route (a route belongs to a zone, a zone to a barangay), MeterBrand, Consumer, Meter, MeterAssignment (one open assignment per meter and per consumer, initial reading), LedgerEntry (append-only; only the Opening kind is used yet, balance = debits minus credits), ImportBatch (idempotency key). Unique rules include TenantId. Nothing in structure or master data is deleted, only made inactive, and a place with active children or consumers cannot be switched off or moved.
**Services:** number series (`INumberSeriesService`, advances the counter on the context and the caller saves with its row, concurrency stamp guards double use), structure, master data, consumers (search by name, account, address, meter no.; filters by barangay, zone, route, class, status; paging; the 360 view; balance and ledger only for callers holding `waterworks:Ledger:View`), meters (assign, take off, faulty), and the consumers import (preview, then commit).
**Import:** one file loads consumers, their meter and an opening balance per row. Every cell is read as text on the server (numbers with thousands separators, several date formats). Preview reports each row's errors and warnings and what it would create; commit is one atomic save; the same key returns the first result and loads nothing twice; problem rows can be skipped; barangays, zones, routes and meter brands named in the file can be created (codes made unique); account numbers come from the series when blank; duplicates in the file or against existing data are errors. Create only: it never updates an existing consumer.
**API:** `structure`, `masterdata`, `consumers` (+ `opening-balance`, `meter`), `meters` (+ `assignments/{id}/remove`), `import/consumers/preview|commit`. Each action checks its catalog permission; the single opening balance uses `Data Import:Run`.
**Web:** Structure (tabs), Master data (tabs), Consumers (filters, paging, new/edit form with barangay-zone-route cascade, 360 page with meter history, assign and take-off dialogs, ledger, opening balance), Meters, Import wizard (Excel or CSV read in the browser, column names matched leniently, template download, options, check, load, result), Home get-started list; menu groups Consumers and Setup filtered by permission; React Hook Form + Zod dialogs.
**Checks:** API 59 tests: registry rules, import behaviours, tenant isolation, an opt-in run of setup + import + search against a real MySQL (`WATERWORKS_TEST_MYSQL`, passed), and HTTP-level tests of the real pipeline (401, 403, plan-required, envelope, JSON dates and enums, query filters, hidden money, 400/404, import idempotency, isolation, every controller permission exists in the catalog). Web: typecheck, 28 tests, production build; the running dev server compiles every new module.
**Not verified:** a click-through in the browser and a call with a real signed-in token; the import with the client's real file. **Not built (slice 2):** consumer status changes (disconnect, reconnect, close), soft delete and merge, change requests, flags and discounts, and updating existing consumers by import.

## 16. Phase 4 as built (2026-12-18)
**Rates.** `RateSet` (scope Location, Barangay, Zone, Route or Consumer; effective from and to; method; active; `LockedAt`) with `RateTier` (classification, optional meter size, `UpTo` inclusive, rate per m³, fixed amount). The pure `TariffCalculator` prices a consumption by both methods (WholeUsageBracket: the whole volume at its tier's rate plus the tier's fixed amount; Progressive: each block at its own rate, a tier's fixed amount once reached), every line rounded to the centavo away from zero, and returns the lines for the bill. Golden tests at 0, 10, 11, 20, 21, 30, 31, 100, fractions, rounding and broken price lists. `RateService`: save with validation (price lists per classification and size; the last tier has no limit; no overlap of active sets of one scope; ends not before starts), a "try it" calculation, and `ResolveAsync(consumer, date)`: most specific scope first (consumer, route, zone, barangay, location), the set in force on the date, a list for the exact meter size before one for any size, falling through to a less specific set when the more specific one has no list for this consumer. A set used by bills is locked (`LockedAt`, to be set by the bill run in Phase 5).
**Periods and schedules.** `BillingPeriod` (year and month, unique, lock) and a `ReadingSchedule` per zone (reader name, reading from and to, bill, due, penalty, disconnection dates, in that order). Create a month, see every active zone with its schedule or "not scheduled", copy the previous schedules forward (each zone's latest earlier schedule moved by the months between, end-of-month safe; zones with none are named), lock and unlock.
**Readings.** `Reading` (one per consumer and period; previous reading kept on the row; current, consumption; state Entered, Approved, Rejected or Unread; flags BelowPrevious, Zero, HighConsumption; source; `ClientUuid` for retried mobile uploads; reviewer). The previous reading is the last entered or approved reading of the same meter assignment, else the meter's initial reading, so a replaced meter starts over. High use = at least 10 m³ and above twice the average of the last three approved months (settings `readings.high-consumption-factor` and `readings.high-consumption-min-volume` override the defaults). The sheet of a route lists active consumers in reading order with previous, average and what was entered; capture saves one or many entries and reports each separately; an approved reading can't be overwritten until rejected; review approves or rejects in batches with a reason; a locked period refuses changes; a reading below the previous one cannot be approved.
**API.** `rates`, `periods`, `readings` (including `readings/periods` and `readings/routes` so a meter reader, who holds only reading permissions, can pick them). `ICurrentUser` supplies "approved by".
**Web.** Rates (list; editor with price lists per classification and size, tier rows, live validation; a "Try it" calculator showing the bill's lines), Billing periods (list; detail with the zone calendar, edit dialogs, copy from previous, lock), Reading entry (period and route pickers, a row per consumer with previous and average, live use and warnings as you type, Enter saves and moves to the next meter, "Not read" with a reason, progress count), Review readings (filters, warnings, approve, reject with a reason), menu groups Readings and Billing, Home get-started list extended.
**Checks.** API 138 tests (golden tariff tests, rate resolution, schedules, readings, review, HTTP flow from a rate set to an approved reading, permissions), plus an opt-in run of the rates, periods and readings flow on real MySQL (passed); web typecheck, 50 tests, production build; the dev server compiles every new module. Migration `RatesPeriodsReadings` applied locally.
**Not verified:** a click-through in the browser. **Not built:** estimated readings, the mobile app's offline sync (the `ClientUuid` and source are ready), approval workflows for rate changes, per-reader assignment by user id, importing readings from a file, and the bill run itself (Phase 5).

## 17. Phase 5 as built (2026-12-18)
**Model.** `BillRun` (one per period and scope: location, barangay, zone or route; no status of its own, it is what its bills are), `Bill` (one per consumer and period; the consumer's name, address, class, place, meter and the rate set used are copied onto it; previous and current reading, consumption; bill, due, penalty and disconnection dates from the zone's schedule; current charges, previous balance, total due; warnings; state Draft, Posted, Released), `BillLine` (kind Water or PreviousBalance), `BillException` (who could not be billed and why). Drafts, their lines and exceptions are really deleted when replaced (`IDisableSoftDelete`); a posted bill is never deleted. Unique: one bill per consumer and period, one bill number per location.
**Calculation.** `BillCalculator` is a pure chain of `IBillStep`s (`WaterChargeStep` from the tariff calculator, `PreviousBalanceStep`); surcharges, discounts and penalties later are more steps. `RateBook` loads every rate set in force once and resolves a consumer in memory (the one place that decides which rate applies; `RateService.ResolveAsync` uses it too).
**Generate.** Active consumers in scope; each is billed from an approved reading, or listed with a reason: no meter, no schedule for the zone, no reading, reading not approved, not read (with the reason), rejected, no rate. Repeatable: drafts are updated in place, consumers no longer billable drop out, newly billable ones are added, posted bills are skipped. Warnings recorded on a bill: no use, high use, credit balance.
**Post.** Refuses stale drafts (a reading rejected or changed, or a rate edited after the proof list: it re-prices every draft and compares). Then, in one save: the previous balance is re-read from the ledger, each bill is numbered from the `bill` series in route and reading order, a ledger entry (kind Bill, dated the bill date, debit = this bill's charges, reference = bill number) is written, and the rate sets used get `LockedAt`. Posting twice is refused. A reading used by a posted bill can no longer be captured over or rejected. **Release** hands out the posted bills.
**Bills-issued count.** `GET billing/usage`: posted and released bills per month (what the Option 2 per-bill charge counts); the console can read it later.
**Documents.** QuestPDF bill (A5, one page per bill, route order, a DRAFT mark on drafts; location name from the token, header and footer lines from the Water Works bill layout), single or whole run; ClosedXML proof list (bills with totals, warnings, and an Exceptions sheet).
**API.** `billing/board`, `runs` (list, generate, get, bills, exceptions, post, release, bills PDF, proof Excel), `bills/{id}` and PDF, `usage`, `bill-settings`. Separate permissions: Bill Run Run, Post, Release, Export; Bill View, Print.
**Web.** Billing cycle (a row per zone: schedule, read and approved progress, warnings, drafts and posted, not billed; "Make bills" per zone or for all), Bill runs (list), Bill run (stat cards, proof list with a bill drawer showing every line, Not billed tab with a link to fix each cause, Make again, Post and Release with confirmations, Print, Proof list Excel), Bill layout (header and footer text; the name comes from Admin), Home get-started list.
**Checks.** API 172 tests (calculator, full run lifecycle, stale refusal, ledger and numbering, scope, isolation, documents, HTTP flow and permissions, downloads); on real MySQL the flow passes and 3,000 consumers take 3.8 s to generate and 6.8 s to post (about 10 s and 18 s at 8,000); web typecheck, 50 tests, production build; dev server compiles every module. Migration `Billing` applied locally.
**Not verified:** a click-through in the browser; the bill layout against the client's real bill (the PDF was viewed as an image). **Not built:** penalties, surcharges, add-ons, discounts, adjustments and credit/debit memos, voiding or reversing a posted bill (slice 2), flat-rate consumers, sending bills by email, the company logo on the bill (Admin has none yet), currency from Admin (bills say PHP).

## 18. Phase 6 as built — Cashiering

**What a cashier can do**
- Open one cash session (opening float), receive payments while it is open, close it by counting the drawer. A difference from the expected cash (float + cash received − cash refunded) must be explained in a note; a closed session is final.
- Receive cash or check (any channel that is not cash needs a reference). Each payment gets the next official receipt number (`official-receipt` series, 8 digits), is credited to the ledger, and is allocated **oldest first** across open items (opening balances and posted bills). Any excess is kept as advance credit.
- Retries are safe: one idempotency key per attempt; the same key returns the same receipt, a different amount under the same key is refused.
- Payment date is today (Asia/Manila business date); backdating only up to the `payments.backdating-max-days` setting (default 0); never the future.
- Reversal needs its own permission, a reason and the reverser's open session. It writes an opposite ledger entry (linked by `ReversesEntryId`), makes the charges open again, and keeps the payment marked Reversed. Cash comes out of the reverser's drawer (nets to zero if same session).
- Undoing a mistaken reversal (`payments/{id}/undo-reversal`, same permission, needs a reason) writes an entry that reverses the reversal, so the payment's own entry stands again with its original date (`LedgerReversals` is the one rule for what stands). Early payment credits come back. Refused for cash once the session it was reversed in is closed, and for an app payment whose reference was uploaded again.
- Official receipt PDF (amount in words, allocations, CANCELLED mark when reversed) using the company name from the token and header/footer from bill settings.
- Cashiers see their own sessions and payments; `Cashiering:Export` (manager) sees all and the collections report (by day, channel, cashier; reversed payments excluded).

**API** `api/v1/cashiering`: channels, session (get/open/close), sessions, lookup, consumers/{id}/due, payments (receive/search/get/reverse/receipt), collections.
**Data**: migration `Cashiering` (CashSession, Payment, PaymentAllocation, `LedgerEntry.ReversesEntryId`). Applied locally.
**Web**: Payments group — Cashier counter (session bar, find consumer, open items with allocation preview, advance warning, receipt print), Payments (search, reverse, receipt), Cash sessions, Collections; Home "Take payments" step.
**Checks**: 218 API tests pass (receivables FIFO, amount in words, session/receive/reverse/close rules, idempotency, backdating, isolation between locations, HTTP flow and permissions, opt-in MySQL flow); web typecheck, 54 tests and build pass.
**Not done / later**: receipt books per cashier, approval for reversals, aging/penalties/adjustments/voiding bills, payment gateway uploads, browser click-through.

## 19. Phase 7 as built — Slice 2, step 1: discounts (M4.4, M2.6, M2.12)

**Rules**
- A **discount type** is data per location: percent or fixed amount off the water charge, optional consumption limit (inclusive, e.g. senior 5% up to 30 m³), required documents, default validity in months, active flag. Code unique per location.
- An **enrollment** ties a consumer to a type. States: Pending → Approved / Rejected; Approved → Revoked; shown as **Expired** once past its renewal date. One pending or in-force enrollment per consumer and type. Approval needs every required document on file and a start and renewal date (default today, plus the type's validity). Rejecting and revoking need a reason. Renewal needs the documents again, extends the date, and a lapsed one restarts from today (no retroactive cover).
- **Billing**: a new `DiscountStep` after the water charge writes one negative `Discount` line per valid enrollment (approved, type active, bill date within the dates, consumption within the limit). Each is taken off what is left of the water charge, so the total never goes below zero; previous balance is not discounted. The ledger is charged the discounted amount. The proof list warns "Discount ends soon" (within 30 days of the bill date). Posting re-checks drafts including discounts, so revoking or approving after the proof list asks for the bills to be made again.
- **Permissions** (new feature `Discount` in the tenant catalog): View, Request (take applications, record documents), Approve (approve, reject, revoke, renew), Manage (edit types). Billing Officer gets View and Request; Location Manager everything; Admin nothing. Applying and deciding are separate on purpose.

**API** `api/v1/discounts`: types (list/create/update), enrollments (search, get, create, documents, approve, reject, revoke, renew). Migration `Discounts` (applied locally).
**Web**: Consumers → Discounts, with Enrollments (search, status, ending within 30 days, actions by state) and Discount types. Bill drawer and PDF show the discount line.
**Checks**: 245 API tests pass (calculation edge cases, type and enrollment rules, in-date billing, stale-draft guard, HTTP flow and permissions, location isolation, opt-in MySQL); tenant catalog tests pass; web typecheck, tests and build pass.
**Not yet**: seeded Senior and Lifeline types per location, a consumer-page discount tag, exceptions log (M9.14), same-person approval check, attachments of the document scans (M1.10). Next in slice 2: penalties (M4.5).

## 20. Phase 8 as built — Slice 2, step 2: penalties (M4.5)

**Rule** (one per location, off until set; Setup → Penalties): a percentage of what is still unpaid or a flat amount per overdue bill; grace days after the bill's penalty date; once per bill or again at every bill run; optional cap as a percentage of the bill's charge (all penalties on one bill together).
**When**: at bill-run generation. A posted bill is overdue when the consumer's new bill date is past its penalty date plus the grace days and part of it is still open. "Open" comes from the ledger by the same oldest-first rule the cashier uses, so partial payments reduce the penalty and a fully paid bill has none. **Changed 2027-01-02:** the first bill after the penalty date (plus grace) charges what was unpaid at the end of that day, leaving out payments dated later, so a bill paid late before the next run is charged too. Later runs use what is still open. Memos and removed bills still reduce it, and a bill that was disputed while disputes hold penalties is charged only on what is still open. Only the bill entries are penalised (not opening balances or earlier penalties: no compounding yet). The penalty is a `Penalty` line on the new bill, described with the bill number and basis, flagged "Has penalty" on the proof list.
**Safety**: only posted bills count towards "already penalised", so making the bills again never doubles a penalty. A draft stays valid if a payment arrives before posting (penalties are fixed by the proof list; the stale check ignores them). Consumers can be marked **penalty exempt** (consumer form and page). Penalties are not discounted.
**Ledger**: on posting, the water charges and the penalties are separate entries (`Bill` and `Penalty`, same bill number), so the cashier's open items show which is which, and payment allocation treats a penalty like any charge.
**API** `api/v1/penalties/rule` (GET/PUT, follows `Location Settings` View/Edit; no new permission codes). Migration `Penalties` (PenaltyRule, `BillLine.SourceLedgerEntryId`, `Consumer.PenaltyExempt`), applied locally.
**Checks**: 263 API tests pass (step maths, validation, overdue/grace boundaries, partial payment, flat, once vs every bill, cap, exempt, regenerate and pay-before-post, ledger split, HTTP permissions, opt-in MySQL); web typecheck, 54 tests and build pass.
**Not yet**: compounding on earlier penalties, dispute hold (M4.12), exemption by classification, penalty waivers/adjustments (next: adjustments and memos), a penalties report.

## 21. Phase 9 as built — Slice 2, step 3: adjustments, credit and debit memos (M4.8, M6.11, M1.7)

**Rules**
- A **credit memo** lowers what a consumer owes, a **debit memo** raises it. A request has a category (billing error, penalty waiver, dispute, goodwill, other), an amount, a required reason, and optionally the posted bill it is about. Drafts cannot be linked (make the bills again instead).
- Requests change nothing. **Approval** needs a different person from the requester (self-approval and self-rejection are refused), takes the next number from its own series (`CM-000001`, `DM-000001`) and writes one `Adjustment` ledger entry dated today, referenced by the memo number. A rejection needs a reason and uses no number. The requester may cancel while pending.
- Credits linked to a bill cannot add up to more than that bill's charges (pending ones count when asking, approved ones when approving). The bill itself is never edited; reprint shows nothing new.
- A penalty waiver is just a credit memo against the bill that carried the penalty.
- Credits are applied like any other credit by the receivables rule (oldest charge first), so they can also leave an advance credit.
- Number series added to the seed (seed version 2): existing locations pick the two new series up by pressing the setup/update on Home once.
- **Permissions** (new feature `Adjustment` in the tenant catalog): View, Request, Approve. Billing Officer: View and Request; Location Manager all.

**API** `api/v1/adjustments` (list, get, bills of a consumer, request, cancel, approve, reject). Migration `Adjustments` (applied locally).
**Web**: Billing → Adjustments (filters, New memo with bill link and remaining-creditable check, approve/reject/cancel by who is looking).
**Checks**: 278 API tests pass (request/approve/reject/cancel rules, separation of requester and approver, numbering, ledger effect, bill credit cap, penalty waiver, list filters, location isolation, HTTP permissions, opt-in MySQL); tenant catalog tests pass; web typecheck, 54 tests and build pass.
**Not yet**: approval levels and amount thresholds, reminders and delegation (M1.15), memo PDF, void of an approved memo (issue the opposite memo), dispute hold, an adjustments report. Next in slice 2: approvals engine, then service applications and fees, disconnection.

## 22. Phase 10 as built — Slice 2, step 4: approvals (M1.7, M1.15, in part)

**Built**
- *(Replaced by approval workflows, see the last section.)* **Second approval for large memos.** Location rule `approvals.second-approval-amount` (0 = off). A credit or debit memo at or above it is marked at request time as needing two approvals. The first (permission `Adjustment:Approve`) moves it to **PartlyApproved**; the second must be a different person, not the requester, holding the new permission `Adjustment:ApproveLarge`, and only then is the memo numbered and written to the ledger. Reject and cancel work in both waiting states; a partly approved memo's credit still counts against its bill's cap.
- **Approvals inbox** (`GET api/v1/approvals/inbox`, Approvals → Inbox): everything waiting for the caller's decision across memos and discount applications, filtered by what the caller may decide (their own requests, and a second approval they cannot give, are left out), oldest and overdue first, with the step needed ("First approval", "Second approval", "Approval"), the waiting time and the link to the page.
- **Reminder time** `approvals.reminder-hours` (default 48): a request that waited longer is marked overdue in the inbox. The inbox refreshes every minute.
- **Approval rules page** (Approvals → Approval rules, follows Location Settings View/Edit).
- Permissions: `Adjustment:ApproveLarge` added to the tenant catalog (Location Manager gets it; Billing Officer does not).
- Migration `Approvals` (the new memo fields), applied locally. Settings are read with defaults when absent, so existing locations need no re-setup.

**Checks**: 286 API tests pass (rules, below/at the amount, two different approvers, the large-amount permission, reject/cancel while partly approved, inbox filtering, overdue ordering, HTTP permissions, opt-in MySQL); web typecheck, 54 tests and build pass.

**Not built (said plainly)**: reminders pushed by email or notification and escalation to a named person (they need the Notification service wired in), delegation for a date range, multi-step workflows for other request types, and approval of rate changes. The inbox is the in-app reminder. Next in slice 2: service applications and fees, disconnection and reconnection.

## 23. Phase 11 as built — Slice 2, step 5: service applications and fees (M2.2, M2.3)

**Flow** (Consumers → New connections): **Applied** (taken at the counter, numbered `SA-000001`, fees copied from the fee schedule) → **Inspected** (site visit result, notes, date, coordinates; a failed inspection ends it as Rejected) → **Approved** → **Installed** → **Completed**. Rejection (with a reason) or cancellation is possible until approval.
- **Approval** (someone other than the person who took the application) creates the consumer account with the next account number, in the new state **Applicant**, and writes one `Fee` ledger debit per fee (deposits marked), referenced by the application number. The applicant is not billed and is not in bill runs.
- **Paying**: the fees are ordinary open items, so the consumer pays them at the cashier counter (the lookup shows the applicant). "Fees paid" is read from the ledger by the same oldest-first rule; an application with no fees counts as paid.
- **Install** needs the fees paid; assigns a meter from stock with its initial reading and date (same rules as assigning a meter to a consumer). **Activate** turns the account Active, so it is billed from the next period.
- **Fee schedule** (`ConnectionFee`): code, amount, deposit or fee, optional classification, active. An application keeps the fees as they were when taken; later price changes do not alter it. Deposits are recorded as deposits; holding and refunding them on closure is later work.
- **Permissions** (new feature `Service Application` in the tenant catalog): View, Create, Inspect, Approve, Install, Manage. Billing Officer: View, Create; Technician: View, Inspect, Install; Location Manager all.
- Seed version 3 adds the `service-application` number series (press the setup/update on Home once; it also covers the memo series of Phase 9 if not done yet).
**API** `api/v1/applications` (fees list/create/update; list, get, apply, cancel, inspect, approve, reject, install, activate). Migration `ServiceApplications` (applied locally).
**Checks**: 301 API tests pass (fee schedule, fee snapshot, inspection, separation of taker and approver, account and ledger creation, pay-then-install, activation and billing state, no-fee path, list filters, isolation, HTTP permissions and 400 messages, opt-in MySQL end to end); tenant catalog tests pass; web typecheck, 54 tests and build pass.
**Not yet**: deposit refund and application on closure (with account closure), document attachments (M1.10), change requests (M2.5), a work order for the installation, meter size matching on install. Next in slice 2: disconnection and reconnection (M2.8, M7.5).

## 24. Phase 12 as built — Slice 2, step 6: disconnection and reconnection (M2.8, M7.4, M7.5)

**Flow** (Consumers → Disconnection): **overdue list** → **work order** (`WO-000001`) **Pending** → **Approved** → **Disconnected** → **Reconnecting** → **Reconnected**. Rejected and Cancelled end an order that has not been carried out.
- **The list** (Disconnection:Request): active consumers with a posted bill past its disconnection date (set per zone in the billing period) that is still unpaid, with the overdue amount (the open part of those bills and of the penalties charged on them, by the cashier's oldest-first rule), the days past, and the total balance. Consumers already on an order are left out; a rejected or cancelled order puts them back. Location rule: the smallest overdue amount worth listing.
- **Work orders** are made for chosen consumers, re-checked at that moment. Approval needs a different person from the lister. The field crew (Disconnection:Execute) marks the cut with date and final reading; if the consumer has paid what was overdue in the meantime the cut is refused and the order is cancelled instead. The consumer becomes **Disconnected** and is not in bill runs.
- **Reconnection**: the lister asks (the location's reconnection fee, if any, is charged to the ledger as a `Fee` referenced by the order); the consumer pays at the cashier; the crew marks it reconnected only when the whole balance is paid; the consumer is Active again and is billed from the next period.
- **Rules** (Location Settings permissions): smallest overdue amount and reconnection fee, on the Rules tab.
- **Permissions** (new feature `Disconnection`): View, Request, Approve, Execute. Billing Officer: View, Request; Technician: View, Execute; Location Manager all.
- **Number series added later now create themselves** the first time they are needed in a location that was set up, so a new series no longer needs the setup button (this also covers the memo and application series).
**API** `api/v1/disconnections` (rules, candidates, orders: create, list, get, approve, reject, cancel, disconnect, request-reconnection, reconnect). Migration `Disconnections` (applied locally).
**Checks**: 318 API tests pass (the list and its amounts, part and full payment, minimum amount, date boundary, order lifecycle, self-approval refused, paid-before-cut refused, reconnection fee and full-payment rule, search, isolation, HTTP permissions, number-series self-creation, opt-in MySQL); tenant catalog tests pass; web typecheck, 54 tests and build pass.
**Not yet**: no-disconnect days and other regulatory rules (REQ-NEW-13: holidays, notice period before cutting), printed notices and the work order sheet, SMS or email notices (need the Notification service), a map or route sort for the crew, the bulk "all overdue" shortcut. Remaining slice 2 items: change requests (M2.5), consumer flags page (M2.6), soft delete and merge (M2.10), flat-rate billing (M4.17), attachments (M1.10), period locking (M1.8), setup checklist (M1.17), operational reports (M9.1).

## 25. Phase 13 as built — Slice 2, step 7: period locking and backdating rules (M1.8, REQ-BIL-2)

Locking and the guards on schedules, readings and bill generation already existed (Phases 3–5). This phase closes the gaps.
- **Locking a month needs every bill of it posted.** A month with draft bills cannot be locked (the message says how many); the period page shows the count.
- **Reopening needs a reason.** Locked by / when and, for a reopening, who / when / why are kept on the period and shown on the page. The last reopening stays on record when the month is locked again.
- **A locked month takes no more bills:** posting a run of a locked month is refused (generating was already). Releasing posted bills is still allowed. Corrections to a locked month go through adjustments (Phase 9).
- **Payments:** a payment dated today is always allowed. A payment dated before today now needs the new permission `Cashiering:Backdate` (Location Manager has it, Cashier does not) and stays within the location's backdating limit (default 0 days), and it cannot be dated into a **locked month**. Reopen the month to allow it.
- Permission `Cashiering:Backdate` added to the tenant catalog. Migration `PeriodLocking` (the lock and reopening fields), applied locally.
**Web**: the period page has "Lock the month" and "Reopen" (with a reason dialog), the draft-bill warning and the lock history.
**Checks**: API tests for each rule above plus HTTP (reopening without a reason is 400, without the permission 403); web typecheck, 54 tests and build pass. Full results in the closing message of the phase.
**Not yet**: locking by an automatic rule (for example after N days), a lock that also covers the penalty and adjustment dates, a cash-session date lock, a period-close report. Remaining slice 2: change requests (M2.5), consumer flags page (M2.6), soft delete and merge (M2.10), flat-rate billing (M4.17), attachments (M1.10), setup checklist (M1.17), operational reports (M9.1).

## 26. Gap closure, slice 1 — as built

Done from the operational-gap list (Phase 14 reports excluded):
- **Account closure with deposit** (gaps 6, 7): `AccountClosure` entity (migration `AccountClosure`), `AccountClosureService`. The deposit held is the deposit fees of the consumer's completed application; it is applied to what is owed (ledger credit "Deposit applied on account closing") and the rest is recorded as refunded. Refused when draft bills exist, when something is still owed after the deposit, when the month is locked, or when already closed. The meter is taken off (final reading, defective flag). Permission `Consumer:Close` (new, in the tenant catalog). Endpoints: `GET consumers/{id}/closure-preview`, `POST consumers/{id}/close`, `GET consumers/{id}/closure`.
- **List exports** (gap 18): `ExportService`, `GET exports/consumers` (`Consumer:Export`, balance column only with `Ledger:View`), `exports/ledger/{id}` (`Ledger:Export`), `exports/payments?from&to` (`Cashiering:Export`, one year at most). Text is always written as text, never as a formula.
- **Fuller consumer page** (gap 12): `GET consumers/{id}/activity` returns recent payments, memos, discounts, applications and disconnection orders, each only if the caller holds that view permission. The page shows them, a closed-account banner, a disconnected banner, Export ledger and Close account buttons.
- Tests: 333 API tests pass; web typecheck, build and 54 tests pass.

Still open from the gap list: browser click-through, Tenant API permission sync check, setup checklist on Home, notifications, audit log screen, change requests, flags, merge/soft delete, flat-rate, surcharges, attachments, delegation, disputes, aging, regulatory rules, gateway payments, meter replacement flow, reading photos/mobile.

## 27. Gap closure, slice 2 — as built

- **Setup checklist** (M1.17): `GET location/checklist` counts what the location has (structure, consumers, rates, periods required; penalty, discounts, connection fees, disconnection rules optional). Home's "Get started" card ticks finished steps and shows "N of M required steps left" / "Ready to bill"; four new steps link to the penalty, discount, fee and disconnection pages.
- **Disconnection regulatory rules** (REQ-NEW-13): two new rules in `DisconnectionRulesDto` and the Rules tab: `NoticeDays` (a consumer is listed only after the disconnection date + notice days) and `NoDisconnectDays` (weekdays like Fri/Sat and dates like 2026-12-25; the cut is refused on those days). Entries are validated and normalised.
- Tests: 337 API tests pass; web typecheck and build pass.

Not done and why: notifications (needs an SMS/email provider decision), payment gateway (needs a provider), mobile reading app and photos (separate client), audit-log screen (needs the audit read API from the platform), flat-rate billing / surcharges / disputes / aging / change requests / flags / merge / attachments / delegation / meter replacement (each needs rules decided with the user first).

## 28. Gap closure, slice 3 — rules as settings, usual defaults

The user asked that open rule questions become **location settings with the usual defaults**.
- **Bill disputes** (M4.12): `BillDispute` (migration `BillDisputes`), `DisputeService`, page `/disputes`. Permissions `Dispute:View/Raise/Resolve` (new, in the tenant catalog). Settings `disputes.hold-penalty` and `disputes.hold-disconnection`, both **on** when never set: a bill with an open dispute gets no penalty (`PenaltyBook.LoadAsync`) and is left out of the disconnection list. One open dispute per bill; closing needs an outcome (resolved or withdrawn); corrections are still memos.
- **Aging / delinquency** (M7.x): `AgingService`, `GET aging`, page `/aging`, Excel `exports/aging`. Setting `aging.buckets`, default **30,60,90** days, one to six boundaries. Charges are aged by ledger date after oldest-first payment, oldest balances first.
- 341 API tests pass; web typecheck and build pass.

Still needing a decision or a provider: notifications, payment gateway, mobile reading, flat-rate and surcharges (rate values), change requests, flags, merge, attachments, delegation, meter replacement, audit-log screen. Next in line to turn into settings-with-defaults: flat-rate billing, surcharges, delegation.

## 29. Gap closure, slice 4 — surcharges and flat-rate billing

- **Surcharges** (M4.15/16): `Surcharge` entity (migration `SurchargesAndFlatRate`), `SurchargeService`, `SurchargeStep` (new `BillLineKind.Surcharge`), page `/surcharges` under Billing. A fixed amount added to every bill, for every consumer or one classification, active or off. None by default: a location with none bills the water charge alone. Follows the Rates permissions. The post-time stale check recomputes with the current surcharges, so a changed surcharge makes drafts "out of date" like a changed rate.
- **Flat-rate billing** (M4.17): `Consumer.FlatRateAmount` (field on the consumer form). Such a consumer is billed that amount monthly with no reading and no meter: one "Flat rate" water line (discounts and penalties still apply); `Bill.ReadingId` and `RateSetId` are now nullable; rate set name "Flat rate". The zone still needs a schedule for the period.
- **Delegation not built**: approval permissions come from the Tenant API's roles, so a date-ranged hand-over belongs in tenant RBAC (temporary role assignment), not in Water Works.
- Bug fixed on the way: `SurchargeService` added a new row to the context before validating, so a rejected duplicate was saved by the next call; it now validates first.
- 345 API tests pass; web typecheck, build and 54 tests pass.

## 30. Phase 14 — operational reports (M9.1) — as built

- `ReportService` with one generic result (title, columns, rows, totals) so one page and one Excel export serve every report: **reading progress** by zone (metered consumers, entered, approved, rejected, could not read, not read yet, % done), **unread meters** with the reason, **bill summary** by zone (bills, drafts, posted, consumption, charges, total due), **collections** by day and channel (collected and reversed), **credit and debit memos** by type and status, **disconnected consumers** (order, date, days off, status, balance). Flat-rate consumers are left out of reading reports (they have no meter).
- Endpoints `GET reports` (catalog), `GET reports/{key}?periodId&from&to`, `GET reports/{key}/xlsx`. Permissions `Water Reports:View` and `Water Reports:Export`, which the catalog already had and nothing used. Page `/reports` with a Reports menu group.
- Dates default to the current month; at most a year; a period report asks for a period.
- 349 API tests pass; web typecheck and build pass.
- Left for later reports: dashboard (`Dashboard:View`), map, ageing is its own page (slice 3).

## Approval workflows — as built (M1.7, M1.15)

- **Workflows** per kind of request (memos, discounts, new connections, disconnections), from a minimum amount (not discounts); the highest matching one wins. Ordered steps, each with approvers (role, person, or anyone with the Approve / ApproveLarge permission), approvals needed, a note requirement, reminders and escalation. Without a workflow, one approval by someone with the permission.
- **A workflow narrows who may decide, never grants it:** approvers need the kind's Approve permission. Nobody approves their own request, or two steps of the same one.
- **"Let Owners and Admins decide any approval step"** (location setting, off by default): they may approve or reject any step, their own requests included; it completes the step and is recorded as an override. Admin still needs the permission.
- **Discount enrollments** can no longer be approved by the person who made them.
- **Delegations** for a range of days; **Reassign** by Owner/Admin (to themselves only with the setting on).
- **Emails** to approvers and requester go to NotificationApi's approval queue directly (not published, so HRIS's push worker never sees them). No broker configured: no emails. Reminders are swept hourly by the API.
- **Member names, emails and roles** come from TenantApi `GET api/v1/internal/members/tenants/{id}` (API key).
- The old second-approval amount became a two-step "Large memos" workflow in migration `ApprovalWorkflows`.
- A workflow with waiting requests can only be switched off.
- **Not built:** parallel approver groups, conditions other than amount, approval of readings, rate changes, disputes, discount renewal or revocation.

## Resolving a dispute with a memo — as built

- `POST disputes/{id}/correct` takes the bill's correct charges and asks for the credit or debit memo for the difference (category Dispute, the usual approvals). Needs `Dispute:Resolve` and `Adjustment:Request`.
- `BillDispute.AdjustmentId` (migration `BillDisputeMemo`) is the last memo asked for. The dispute stays **Open** while it waits, so the penalty and disconnection holds stay; approving the memo resolves it in the same save. A rejected or cancelled memo leaves it open.
- Refused while another memo on the bill is waiting, since the difference is worked out from approved memos only.
- Bill numbers on Bill disputes and Adjustments open the bill's details (`BillLink`).

## Early payment incentives (M4.14, M9.10) — as built

- `EarlyPaymentRule` (migration `EarlyPaymentRules`), `EarlyPaymentService`, `api/v1/early-payments`, tab **Early payment** in Charges. Location Settings permissions. Every location starts with one (see Statement remarks).
- Two timings: **BeforeDueDate** (paid in full N days before due) and **MonthsAhead** (paid N months before due, from money paid in advance; checked bill by bill). Percent of the paid bill's water charge after discounts, or a fixed amount; ceiling, classification, bill-date window. The start date is required, so a new rule never rewards old bills by surprise.
- `EarlyPaymentBook` works out from the ledger the day each posted bill was covered (credits in date order, oldest charges first). The payment that settles a bill in time (counter or uploaded) credits the incentive in the same save: a ledger entry of kind `EarlyPayment` whose reference is the bill (`EarlyPaymentCredits`), so the next bill is lower by its opening balance. Reversing the payment takes the credit back. Only a bill settled without a payment after it (money paid in advance) still waits: `EarlyPaymentStep` takes that incentive off the **next** bill as a `BillLineKind.EarlyPayment` line, after every charge, never more than that bill's charges without penalties. One incentive per paid bill (the largest). The line keeps the paid bill's ledger entry, which is what stops a second one.
- Posting refuses drafts whose incentives changed (a payment reversed). A reversal after posting is corrected with a debit memo.
- When the last day falls before the bill date (a due date closer than the rule's days), it is the bill date instead, so the statement always shows an amount that can be earned.
- **Limit:** incentives credited with the payment are not in the Discounts column of the revenue report; only the lines on bills are.
- Report `early-payments` lists both kinds. The Discounts column of the revenue report includes incentives. The consumer ledger has its own **Early payment discount** column with both kinds (a credit shows on the bill that earned it), and **Maintenance fee** and **E-VAT** columns. Bill lines keep only the surcharge's name, so these two go by name: the location's current VAT name or "E-VAT", and any surcharge with "maintenance" in its name.
- **Not built:** presets, import and Try a bill for incentives; an incentive on an account's final charge.

## Starting water rates — as built

- The setup (`SeedDefaults` version 7) gives a location with no rate set **Starting water rates**: whole location, whole usage, from January 1 of last year. Residential and Government: 100.00 up to 10 m³, then 16.67 / 21.09 / 45.00 a m³ (to 20, to 30, above), the tariff of the earlier system. Commercial and Industrial: twice that.
- They are an **example**: the location puts its approved tariff in before the first bill. Any rate set of its own, even one turned off, stops the seeding.

## Purge and reseed — as built

- Settings → Development → **Purge and reseed** calls `POST api/v1/development/purge-and-reseed`. Needs Location Settings:Edit. On when the API runs as Development; on a server only while `Development__AllowPurge=true` is in its `.env`. Off, the API answers 404 and the page hides the section (it asks `GET api/v1/development`).
- `LocationResetService` deletes every row of the **current location** (soft-deleted ones too), tells Admin its consumers are gone, and runs the setup, in one transaction. The audit trail and other locations are kept.

## Statement remarks — as built

- The setup (since `SeedDefaults` version 5) gives a location with no penalty a **Late payment charge** (5% of what is unpaid, once) and one with no incentive an **Early payment discount** (5% of the water charge, paid in full 5 days before the due date), both on, from the day of the setup. Locations already set up get them at the next start. A location with any rule of its own, even one turned off, is left alone.
- **REMARKS** always shows the charge for late payment, the early payment discount and the senior citizen discount. The first two are what the **next** bill will add or take off (`BillRemarks`, same prices as the bill run), so they are not in the total. The senior discount is the one this bill was given, 0.00 when there is none.
- The notes give the last day for each, and "FOR DISCONNECTION. DISREGARD IF PAID" prints on every bill with something to pay.
- The remarks are worked out when the statement is printed, so a reprint follows the rules in force then.

## Advances on the statement — as built

- A bill starts from the ledger balance, so an advance (a payment above what was owed, or a credit memo) is applied by itself. It is read when the drafts are made and again at posting, so a payment received in between counts. What the bill does not use stays for the next one.
- The Statement of Account has an **Advance payment / credit** part when there is one: the advance before the bill, the part applied to it, and what is left. The total amount due never goes below zero, and a covered bill says there is nothing to pay instead of the disconnection and penalty notes.
- An early payment discount credited since the last bill was posted is named in that part (**Includes early payment discount**, with the month that earned it). It is part of the advance, so no total changes. It goes by when the credit was saved, not its date, so it also shows when bills are made ahead. When an old balance used some of it up, only the note tells of it.
- The figures (`UnpaidBefore`, `AdvanceBefore`, `AdvanceApplied`, `AdvanceLeft`, `AmountToPay`) come from the stored `PreviousBalance` and `TotalDue`, so older bills print the same way. The bill lists, the proof list and the reports (bill summary, consumer ledger, revenue by classification) split it the same way (`BillTotal`): Total due is never negative and **Advance left** has its own column, split per bill before adding up. `Bill.TotalDue` itself stays signed.

## Connection transfers — as built

- Moves a connection on the **same account** (number, ledger, bills and deposit stay). `ConnectionTransfer` with its charges (migration `ConnectionTransfers`), `TransferService`, `api/v1/transfers`, page `/transfers`, action on the consumer's page, history under Applications and work orders. Uses the Service Application permissions: Create asks, documents and cancels; Inspect; Approve; Install records the move.
- Two kinds: **NewSite** (new address and route) and **Relocation** (same property, address and route stay). Steps: ForInspection, ForApproval, Approved, Completed; or Rejected, Cancelled. One open transfer per consumer; it blocks closing the account.
- **Settings › Transfers** (`transfers.*`), with the usual practice as defaults: inspection and approval (every transfer, new address only, never), what is paid first (everything, overdue bills, nothing), exceptions, own charges first, a fee per kind (0), disconnected consumers (no), charge usage at the move (no), documents and whether they are required.
- An **unpaid exception** has a reason and is always approved by someone else, even where approval is off. Payment is checked at the move, not at the request.
- Charges go on the ledger when the transfer is cleared. Cancelling reverses them; refused once one is paid.
- **Meter:** the same one moves and the next bill covers the whole month. Another meter, or the usage setting, charges the old usage at the move (`FinalCharge`); a meter that can't be read is settled at the last reading on file. After that, the previous bill can't be removed.
- **Limit:** usage charged at the move is priced on its own, so the minimum can apply twice in that month, as with a disconnection.
- **Not built:** change of owner (needs its own final bill and deposit settlement), printed transfer form, file upload of the documents.

## Last usage when a meter is taken off — as built

- **Take off** on the consumer's page charges the usage since the last bill (`FinalCharge`, as at a disconnection or a transfer). Before, the final reading was only recorded and that usage was never billed. Columns on `MeterAssignment` (migration `MeterTakeOffCharge`), preview at `GET meters/assignments/{id}/remove-preview`.
- A reading is required, or the reason there is none: the usage is then charged up to the last reading on file. Flat-rate consumers need neither. Refused when there is usage but no rate, in a locked month, or dated in the future.
- Readings and draft bills not posted yet are replaced by the charge. The last bill made from that meter can't be removed afterwards.
- **Limits:** the minimum charge can apply twice in that month. Meters taken off earlier are not charged afterwards: use a debit memo.
- **Closing an account** charges the last usage the same way, before the deposit is applied, so the deposit pays for it. A last usage the deposit doesn't cover stops the closing: the meter is taken off first, which puts the charge on the account to be collected.

- **Correcting an installed date or starting reading** (`PUT meters/assignments/{id}/installation`, Meter:Edit): allowed until a posted bill, a disconnection or a settled move has counted from it. For a new starting reading, entered readings are worked out again; an approved one must be rejected first, and one in a locked month stops it. The date can't be in the future, after the meter's first reading, or before the previous meter came off. The installation on the application is corrected too.

## Consumers left out of a month's bills — as built

- **Before:** a month that was read but not billed was never charged, because the next bill counted from that reading, and a month could be locked without a word about it.
- **Catch-up** (`CatchUpBook`, migration `UnbilledMonths`): the next bill goes back to the last settled reading. A month with its own reading is charged by it; a month that was not read gets an even share of the next reading (whole m³, the rest to the later months). Flat-rate consumers left out for want of a schedule are charged that month too, back to their last bill.
- The earlier months are kept in `BillCoveredMonth`. While that bill is posted, those months are not billed again and their readings can't change; removing the bill frees them. An earlier month with its own draft is not taken along. Posting refuses a bill whose earlier months changed since it was made.
- Months that don't count: before the meter was fitted, wholly disconnected, already billed, or locked as "Don't charge it".
- **Settings › Unbilled months** (`billing.catch-up`, on; `billing.catch-up-pricing`, ByMonth or Together). The pricing also applies to months not read, with catch-up off. A discount's consumption limit is judged month by month.
- **Locking** (`GET periods/{id}/unbilled`): lists active consumers without a bill and why, needs a reason, and asks whether water already read goes on the next bill. Count, reason and choice stay on the period. Months locked before this have no choice recorded and count as not charged, so old months are not billed by surprise.
- `FinalCharge` (disconnection, transfer, take-off, closing) follows the same choice.
- **Limits:** every month is priced at the rate of the new bill's date. Fixed add-ons, fixed discounts, ceilings and installments count once on the bill. A last usage over several months is priced as one.

## Classification analytics — as built

- Page `/analytics/classifications` (`ClassificationAnalytics`, area `classifications`, `Water Reports:View`): each classification's share of the consumers beside its share of the water, the billing and what is owed; counts with active and disconnected; averages per bill; classifications per zone; bills and averages by month. Zone filter only.
- **Consumers** are active and disconnected connections, today. Applicants and closed accounts are left out, but what closed accounts owe is counted.
- Classifications are ranked once by consumers, so each keeps its color on every chart of the page. Above six, the smallest become Others on the charts; the breakdowns list them all.
- **Limit:** there is no history of a consumer's classification, so past bills count under the one they have now.

## Repairs and maintenance (M8.1, M8.2, M8.5, M8.7) — as built

- **Service requests** (`SR-`, `/service-requests`): what is reported, by whom, where and how. Each is put under a new or existing job, marked as a duplicate, or closed without a job with a reason. Closing the job resolves its requests; cancelling or rejecting it opens them again.
- **Job orders** (`JO-`, `/job-orders` as list, board and map; `/my-jobs` for technicians): ForApproval, Ready, Assigned, InProgress, OnHold, Done, Closed; or Rejected, Cancelled. The state is a concurrency token. Every step is a line in `JobOrderEvent`. The technician is an employee in Admin (`TechnicianEmployeeId`, migration `JobOrderTechnicianEmployee`) or a member who does field work; `TechnicianName` is empty when there is none. TenantApi's `employees/lookup` also allows `waterworks:Job Order:Assign`.
- **What a job took:** finishing also records the lines used (`FinishRequest.Lines`), with the crew and the hours worked filled in. The completion report prints personnel, materials, other costs and a cost summary. Lost water is valued at the cost to produce 1 m³ (setting `maintenance.water-cost`, copied to `JobOrder.WaterUnitCost` on finishing; a job finished before it was set uses the current one). Migration `JobOrderWaterCost`.
- **Approval** uses the workflows (`ApprovalType.JobOrder`), from an estimate set in **Settings › Repairs** (`maintenance.*`). Emergencies may start first and have a report of their own. Jobs of a schedule need none.
- **Deadlines:** hours to respond and to repair per problem type and priority, copied to the job. Time on hold moves the repair deadline (a setting).
- **Costs:** materials (price list, price copied), labor (hours × rate) and other costs, planned and actual. A job can replace the consumer's meter when it is finished; the old meter's last usage is charged as at Take off.
- **Materials are the company's shared items**, with their units and categories (`Material`, `MaterialUnit`, `MaterialCategory` are `ISharedRecord`; `SharedRecordLink.Items.cs`): added or changed here, in Admin (Shared records) or in Procurement, they are the same record with the same Id. Only the price is Water Works' own. A location's first link (`LocationProfile.ItemsLinkedAt`) sends its materials and asks for the company's items. The unit is chosen once.
- **Assets are shared records too** (`MasterRecordKind.Asset`, migration `SharedAssets`): code, name, address, specification, manufacturer and whether it is in use go to Admin with the same Id; a location's first link (`LocationProfile.AssetsLinkedAt`) sends the ones it has. They are added and retired here only; Admin edits the other basic details. Accounting links a fixed asset to one (`FixedAsset.CompanyAssetId`), chosen by finance, so nothing starts to depreciate by itself. The serial number, date and price are not sent. Release TenantApi first.
- **Crew people are Admin's employees** (`CrewMember.EmployeeId`, read through TenantApi's `employees/lookup` with the caller's token), or members who do field work without being employees. Names follow `EmployeeChanged`; someone who left stays listed, and is no longer offered for labor. `UserId` comes from the member with the employee's email. Migration `SharedMaterialsAndEmployees`; TenantApi first, as it lets `Maintenance:View/Manage` read items and look up employees.
- **Charging the consumer:** once on the ledger (`Fee`) or as installments (`ConsumerCharge`). Undoing is refused once any of it is paid or billed. An open chargeable job blocks closing the account.
- **Assets, schedules, water interruptions** (`WI-`): `MaintenancePlanWorker` makes due jobs hourly; a unique index on plan and due date stops doubles. Interruption notices are printed, and emailed when chosen.
- **Interruption emails:** saving raises `WaterInterruption.EmailRound` when consumers should hear something (announced, times or zones changed, back, cancelled). `InterruptionEmailWorker` (every 30 seconds, about two emails a second, only with a broker) then works out who has not been told of that round, one email per address (`InterruptionEmail`), and hands them to NotificationApi. Opt-out is per account: `Consumer.NoInterruptionEmails`, on by default for now (migration `NoInterruptionEmailsByDefault` turned it on for existing consumers), set by the office on the consumer form; a consumer portal can write the same field later. "Emailed" means handed over, not delivered.
- **Bell in the header:** `UserNotification`, one row per person, added in the same save as the event (`Notify.Add`): approvals waiting or decided, jobs given to a technician or crew, interruptions (members with Maintenance:View). Works without a broker; the page asks again every minute. Migration `InterruptionEmailsAndNotifications`.
- **Permissions:** Service Request, Job Order, Maintenance; new system role Maintenance Supervisor. TenantApi is released first, then the API (migration `MaintenanceJobOrders`, seed version 8), then the web app.
- **All reports** (`/reports`) lists every report by section with a search. The side menu has only that page and Scheduled reports; each report is still found with Ctrl K and can be pinned (`NavItem.under`).
- **Reports:** 21 under Maintenance (`ReportService.Maintenance.cs`), which can be scheduled like the others. Analytics area `maintenance`.
- **Limits:** costs are for the job's own record, with no accounting entry. Repeat repairs at a place compare the distance between pins, so a job without a pin, consumer or asset is never a repeat.
- **Not built:** photos, stock on hand, offline use, text messages to crews and consumers, job orders for disconnections, installations and transfers (they keep their own flows).

## Walking order — as built

- `SortOrder` on Zone and Route (migration `WalkingOrder`, which numbers what exists by name, so no list changes). Everything sorted by zone and route follows it, then the name: consumers, reading review, bill runs and printed bills, schedules, notices, crew sheet, reports. Barangays are still by name.
- Zones, routes and consumers are numbered in tens (`WalkingOrder.Next`); a new one goes last, also from an import.
- Structure → Routes → **Arrange consumers** (`/structure/routes/$id/arrange`, Consumer:Edit): drag, arrows or a place number, reverse, save. `PUT structure/routes/{id}/walk` takes everyone on the route and is refused if the route changed since. Closed accounts are left out and keep their number.
- **After which consumer** on a new connection application and on New consumer (`AfterConsumerId`, migration `AfterConsumer`): the account gets a number between that neighbor and the next. With no room, the route is numbered again in tens. The inspection can set or change it (`InspectRequest.Place`). An application is placed at approval; if the neighbor left the route or closed by then, it goes last.
- **Limit:** a printed batch follows the consumer's route today, so bills of someone moved since then sort with the new route.

import { lazy, Suspense } from "react";
import { Spin } from "antd";
import {
  createRootRoute,
  createRoute,
  createRouter,
  Outlet,
  redirect,
} from "@tanstack/react-router";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { AREAS, REPORTS_EXPORT, REPORTS_VIEW } from "@/app/modules/analytics/constants/areas.const";
import type { AnalyticsArea } from "@/app/modules/analytics/models/analytics.model";
import { APPROVE_PERMISSIONS } from "@/app/modules/approvals/models/approval.model";
import { findImportKind } from "@/app/modules/import/constants/import-kinds";
import { mayImport } from "@/app/modules/import/utils/may-import";
import { JOB_EXECUTE, JOB_VIEW, MAINTENANCE_VIEW, REQUEST_VIEW } from "@/app/modules/maintenance/constants/permission.const";
import { MainLayout } from "@/app/layouts/main-layout/main-layout";
import { ensureSignedIn, leaveForAdmin } from "./sign-in";
import { NotFoundPage } from "./not-found-page";

const Home = lazy(() => import("@/app/modules/home/home"));
const Structure = lazy(() => import("@/app/modules/structure/pages/structure"));
const ArrangeRoute = lazy(() => import("@/app/modules/structure/pages/arrange-route"));
const MasterData = lazy(() => import("@/app/modules/master-data/pages/master-data"));
const ConsumerList = lazy(() => import("@/app/modules/consumers/pages/consumer-list"));
const ConsumerForm = lazy(() => import("@/app/modules/consumers/pages/consumer-form"));
const ConsumerDetail = lazy(() => import("@/app/modules/consumers/pages/consumer-detail"));
const ConsumerLedger = lazy(() => import("@/app/modules/consumers/pages/consumer-ledger"));
const ConsumerMap = lazy(() => import("@/app/modules/map/pages/consumer-map"));
const MeterList = lazy(() => import("@/app/modules/meters/pages/meter-list"));
const RateList = lazy(() => import("@/app/modules/rates/pages/rate-list"));
const RateForm = lazy(() => import("@/app/modules/rates/pages/rate-form"));
const PeriodList = lazy(() => import("@/app/modules/periods/pages/period-list"));
const PeriodDetail = lazy(() => import("@/app/modules/periods/pages/period-detail"));
const ReadingEntry = lazy(() => import("@/app/modules/readings/pages/reading-entry"));
const ReadingReview = lazy(() => import("@/app/modules/readings/pages/reading-review"));
const BillingCycle = lazy(() => import("@/app/modules/billing/pages/billing-cycle"));
const BillRunList = lazy(() => import("@/app/modules/billing/pages/bill-run-list"));
const BillRun = lazy(() => import("@/app/modules/billing/pages/bill-run"));
const DiscountsPage = lazy(() => import("@/app/modules/discounts/pages/discounts"));
const ChargesPage = lazy(() => import("@/app/modules/charges/pages/charges"));
const HelpCenterPage = lazy(() => import("@/app/modules/help/pages/help-center"));
const ApprovalWorkflowEditPage = lazy(() => import("@/app/modules/approvals/pages/approval-workflow-edit"));
const DashboardPage = lazy(() => import("@/app/modules/dashboard/pages/dashboard"));
const AnalyticsPage = lazy(() => import("@/app/modules/analytics/pages/analytics-page"));
const ScheduledReportsPage = lazy(() => import("@/app/modules/reports/scheduled-reports"));
const ProductionPage = lazy(() => import("@/app/modules/production/pages/production"));
const ReportListPage = lazy(() => import("@/app/modules/reports/report-list"));
const ReportsPage = lazy(() => import("@/app/modules/reports/reports"));
const DisputesPage = lazy(() => import("@/app/modules/disputes/disputes"));
const AgingPage = lazy(() => import("@/app/modules/aging/aging"));
const AdjustmentsPage = lazy(() => import("@/app/modules/adjustments/pages/adjustments"));
const ApprovalInboxPage = lazy(() => import("@/app/modules/approvals/pages/approval-inbox"));
const ApprovalWorkflowsPage = lazy(() => import("@/app/modules/approvals/pages/approval-workflows"));
const ApprovalDelegationsPage = lazy(() => import("@/app/modules/approvals/pages/approval-delegations"));
const ApplicationsPage = lazy(() => import("@/app/modules/applications/pages/applications"));
const TransfersPage = lazy(() => import("@/app/modules/transfers/pages/transfers"));
const ForDisconnectionPage = lazy(() => import("@/app/modules/disconnections/pages/for-disconnection"));
const DepositsPage = lazy(() => import("@/app/modules/deposits/deposits"));
const DisconnectionsPage = lazy(() => import("@/app/modules/disconnections/pages/disconnections"));
const Counter = lazy(() => import("@/app/modules/cashiering/pages/counter"));
const Payments = lazy(() => import("@/app/modules/cashiering/pages/payments"));
const Sessions = lazy(() => import("@/app/modules/cashiering/pages/sessions"));
const Collections = lazy(() => import("@/app/modules/cashiering/pages/collections"));
const ImportPage = lazy(() => import("@/app/modules/import/pages/import-page"));
const SettingsPage = lazy(() => import("@/app/modules/settings/pages/settings"));
const ServiceRequestsPage = lazy(() => import("@/app/modules/maintenance/pages/service-requests"));
const JobOrdersPage = lazy(() => import("@/app/modules/maintenance/pages/job-orders"));
const JobOrderPage = lazy(() => import("@/app/modules/maintenance/pages/job-order"));
const MyJobsPage = lazy(() => import("@/app/modules/maintenance/pages/my-jobs"));
const SchedulesPage = lazy(() => import("@/app/modules/maintenance/pages/schedules"));
const AssetsPage = lazy(() => import("@/app/modules/maintenance/pages/assets"));
const AssetDetailPage = lazy(() => import("@/app/modules/maintenance/pages/asset-detail"));
const InterruptionsPage = lazy(() => import("@/app/modules/maintenance/pages/interruptions"));
const Migration = lazy(() => import("@/app/modules/migration/pages/migration"));

function PageLoading() {
  return (
    <div className="flex h-64 items-center justify-center">
      <Spin />
    </div>
  );
}

// Signing in and choosing a company are pages of the Admin app; these paths just hand over to it.
const SIGN_IN_PATHS = ["/login", "/select-tenant"];

// Every page needs a signed-in person in a company; sign-in itself lives in the Admin app.
const rootRoute = createRootRoute({
  beforeLoad: ({ location }) =>
    SIGN_IN_PATHS.includes(location.pathname)
      ? undefined
      : ensureSignedIn(window.location.origin + location.href),
  component: () => <Outlet />,
  notFoundComponent: NotFoundPage,
});

const indexRoute = createRoute({
  getParentRoute: () => rootRoute,
  path: "/",
  beforeLoad: () => {
    throw redirect({ to: "/home" });
  },
});

const layoutRoute = createRoute({
  getParentRoute: () => rootRoute,
  id: "main",
  component: MainLayout,
});

/** A page of the main layout: lazily loaded, behind the permission its menu entry names. */
function page(path: string, Component: React.ComponentType, permission?: string | string[]) {
  return createRoute({
    getParentRoute: () => layoutRoute,
    path,
    beforeLoad: () => {
      if (permission && !authStorage.hasAnyPermission(...[permission].flat())) throw redirect({ to: "/home" });
    },
    component: () => (
      <Suspense fallback={<PageLoading />}>
        <Component />
      </Suspense>
    ),
  });
}

/** An old page's address, sent on to its tab of the Charges page. */
function redirectTo(path: string, tab: string) {
  return createRoute({
    getParentRoute: () => layoutRoute,
    path,
    beforeLoad: () => {
      throw redirect({ to: "/charges/$tab", params: { tab } });
    },
  });
}

const homeRoute = page("home", Home);
const migrationRoute = page("migration", Migration, ["waterworks:Data Import:Run", "waterworks:Location Settings:View"]);
const settingsRoute = page("settings", SettingsPage, "waterworks:Location Settings:View");
const settingsSectionRoute = page("settings/$section", SettingsPage, "waterworks:Location Settings:View");
const structureRoute = page("structure", Structure, "waterworks:Structure:View");
const structureTabRoute = page("structure/$tab", Structure, "waterworks:Structure:View");
const arrangeRouteRoute = page("structure/routes/$id/arrange", ArrangeRoute, "waterworks:Consumer:Edit");
const masterDataRoute = page("master-data", MasterData, ["waterworks:Master Data:View", MAINTENANCE_VIEW]);
const masterDataTabRoute = page("master-data/$tab", MasterData, ["waterworks:Master Data:View", MAINTENANCE_VIEW]);
const consumersRoute = page("consumers", ConsumerList, "waterworks:Consumer:View");
const consumerNewRoute = page("consumers/new", ConsumerForm, "waterworks:Consumer:Create");
const consumerDetailRoute = page("consumers/$id", ConsumerDetail, "waterworks:Consumer:View");
const consumerLedgerRoute = page("consumers/$id/ledger", ConsumerLedger, "waterworks:Ledger:View");
const consumerEditRoute = page("consumers/$id/edit", ConsumerForm, "waterworks:Consumer:Edit");
const mapRoute = page("map", ConsumerMap, "waterworks:Consumer:View");
const metersRoute = page("meters", MeterList, "waterworks:Meter:View");
// Each import takes the permission of what it loads. The old address is the consumer import's.
const importOldRoute = createRoute({
  getParentRoute: () => layoutRoute,
  path: "import",
  beforeLoad: () => {
    throw redirect({ to: "/import/$kind", params: { kind: "consumers" } });
  },
});
const importRoute = createRoute({
  getParentRoute: () => layoutRoute,
  path: "import/$kind",
  beforeLoad: ({ params }) => {
    const kind = findImportKind(params.kind);
    if (!kind || !mayImport(kind)) throw redirect({ to: "/home" });
    if (kind.formPath) throw redirect({ to: kind.formPath });
  },
  component: () => (
    <Suspense fallback={<PageLoading />}>
      <ImportPage />
    </Suspense>
  ),
});
const ratesRoute = page("rates", RateList, "waterworks:Rates:View");
const rateNewRoute = page("rates/new", RateForm, "waterworks:Rates:Create");
const rateDetailRoute = page("rates/$id", RateForm, "waterworks:Rates:View");
const periodsRoute = page("periods", PeriodList, "waterworks:Billing Schedule:View");
const periodDetailRoute = page("periods/$id", PeriodDetail, "waterworks:Billing Schedule:View");
const readingEntryRoute = page("readings/entry", ReadingEntry, "waterworks:Reading:Capture");
const readingReviewRoute = page("readings/review", ReadingReview, "waterworks:Reading:View");
const billingCycleRoute = page("billing/cycle", BillingCycle, "waterworks:Bill Run:View");
const billRunsRoute = page("billing/runs", BillRunList, "waterworks:Bill Run:View");
const billRunRoute = page("billing/runs/$id", BillRun, "waterworks:Bill Run:View");
// Bill layout is a section of Settings now; its old address still leads there.
const billLayoutRoute = createRoute({
  getParentRoute: () => layoutRoute,
  path: "billing/layout",
  beforeLoad: () => {
    throw redirect({ to: "/settings/$section", params: { section: "bill-layout" } });
  },
});
const discountsRoute = page("discounts", DiscountsPage, "waterworks:Discount:View");
const chargesRoute = page("charges", ChargesPage, ["waterworks:Rates:View", "waterworks:Location Settings:View", "waterworks:Discount:View", "waterworks:Service Application:Manage"]);
const chargesTabRoute = page("charges/$tab", ChargesPage, ["waterworks:Rates:View", "waterworks:Location Settings:View", "waterworks:Discount:View", "waterworks:Service Application:Manage"]);
// The pages these two used to be: kept so bookmarks and old links land on the right tab of Charges.
const helpRoute = page("help", HelpCenterPage);
const helpArticleRoute = page("help/$articleId", HelpCenterPage);
const penaltiesRoute = redirectTo("penalties", "penalties");
const surchargesRoute = redirectTo("surcharges", "surcharges");
const scheduledReportsRoute = page("reports/scheduled", ScheduledReportsPage, REPORTS_EXPORT);
const productionRoute = page("production", ProductionPage, ["waterworks:Reading:View", "waterworks:Reading:Capture"]);
const reportRoute = page("reports/$key", ReportsPage, REPORTS_VIEW);
const reportListRoute = page("reports", ReportListPage, REPORTS_VIEW);
const dashboardRoute = page("dashboard", DashboardPage, "waterworks:Water Reports:View");
const analyticsRoutes = (Object.keys(AREAS) as AnalyticsArea[]).map((area) => page(`analytics/${area}`, () => <AnalyticsPage key={area} area={area} />, REPORTS_VIEW));
// The one page they all used to be.
const analyticsOldRoute = createRoute({
  getParentRoute: () => layoutRoute,
  path: "analytics",
  beforeLoad: () => {
    throw redirect({ to: "/analytics/billing" as "/home" });
  },
});
const disputesRoute = page("disputes", DisputesPage, "waterworks:Dispute:View");
const agingRoute = page("aging", AgingPage, "waterworks:Ledger:View");
const adjustmentsRoute = page("adjustments", AdjustmentsPage, "waterworks:Adjustment:View");
const approvalInboxRoute = page("approvals/inbox", ApprovalInboxPage, APPROVE_PERMISSIONS);
const approvalWorkflowsRoute = page("approvals/workflows", ApprovalWorkflowsPage, "waterworks:Location Settings:View");
const approvalWorkflowNewRoute = page("approvals/workflows/new", ApprovalWorkflowEditPage, "waterworks:Location Settings:Edit");
const approvalWorkflowEditRoute = page("approvals/workflows/$id", ApprovalWorkflowEditPage, "waterworks:Location Settings:View");
const approvalDelegationsRoute = page("approvals/delegations", ApprovalDelegationsPage, [...APPROVE_PERMISSIONS, "waterworks:Location Settings:View"]);
const applicationsRoute = page("applications", ApplicationsPage, "waterworks:Service Application:View");
const transfersRoute = page("transfers", TransfersPage, "waterworks:Service Application:View");
const forDisconnectionRoute = page("disconnections/due", ForDisconnectionPage, "waterworks:Disconnection:Request");
const depositsRoute = page("deposits", DepositsPage, "waterworks:Ledger:View");
const disconnectionsRoute = page("disconnections", DisconnectionsPage, "waterworks:Disconnection:View");
const serviceRequestsRoute = page("service-requests", ServiceRequestsPage, REQUEST_VIEW);
const jobOrdersRoute = page("job-orders", JobOrdersPage, JOB_VIEW);
const jobOrderRoute = page("job-orders/$id", JobOrderPage, JOB_VIEW);
const myJobsRoute = page("my-jobs", MyJobsPage, JOB_EXECUTE);
const schedulesRoute = page("maintenance/schedules", SchedulesPage, MAINTENANCE_VIEW);
const assetsRoute = page("maintenance/assets", AssetsPage, MAINTENANCE_VIEW);
const assetRoute = page("maintenance/assets/$id", AssetDetailPage, MAINTENANCE_VIEW);
const interruptionsRoute = page("maintenance/interruptions", InterruptionsPage, MAINTENANCE_VIEW);
const counterRoute = page("cashiering/counter", Counter, "waterworks:Cashiering:Receive");
const paymentsRoute = page("cashiering/payments", Payments, "waterworks:Cashiering:View");
const sessionsRoute = page("cashiering/sessions", Sessions, "waterworks:Cashiering:View");
const collectionsRoute = page("cashiering/collections", Collections, "waterworks:Cashiering:Export");

// Signed in already (here or in another app): carry on at their start page. Otherwise ensureSignedIn leaves for Admin.
const signInRoutes = SIGN_IN_PATHS.map((path) =>
  createRoute({
    getParentRoute: () => rootRoute,
    path,
    beforeLoad: async () => {
      await ensureSignedIn(window.location.origin + "/home");
      throw redirect({ to: "/home" });
    },
    component: () => null,
  }),
);

// Pages that live in the Admin app. The shared plan, storage and help components link to them.
function movedToAdmin(path: string) {
  const route = createRoute({
    getParentRoute: () => rootRoute,
    path,
    beforeLoad: ({ location }) => leaveForAdmin(location.href),
    component: () => null,
  });
  return route.addChildren([
    createRoute({ getParentRoute: () => route, path: "$", component: () => null }),
  ]);
}

// Single pages of the Admin app (no sub-paths): the plan and storage banners link here. Water Works' own
// billing pages (/billing/cycle, /billing/runs, ...) are not Admin's, so "billing" is not a catch-all.
function adminPage(path: string) {
  return createRoute({
    getParentRoute: () => rootRoute,
    path,
    beforeLoad: ({ location }) => leaveForAdmin(location.href),
    component: () => null,
  });
}

const routeTree = rootRoute.addChildren([
  indexRoute,
  ...signInRoutes,
  adminPage("billing"),
  adminPage("billing/plans"),
  adminPage("billing/storage"),
  movedToAdmin("security"),
  layoutRoute.addChildren([
    homeRoute,
    migrationRoute, settingsRoute, settingsSectionRoute, structureRoute, structureTabRoute, arrangeRouteRoute, masterDataRoute,
    consumersRoute, consumerNewRoute, consumerDetailRoute, consumerLedgerRoute, consumerEditRoute,
    mapRoute, metersRoute, importOldRoute, importRoute,
    ratesRoute, rateNewRoute, rateDetailRoute, periodsRoute, periodDetailRoute, readingEntryRoute, readingReviewRoute,
    billingCycleRoute, billRunsRoute, billRunRoute, billLayoutRoute,
    disconnectionsRoute, forDisconnectionRoute, depositsRoute, applicationsRoute, transfersRoute, approvalInboxRoute, approvalWorkflowsRoute, approvalWorkflowNewRoute, approvalWorkflowEditRoute, approvalDelegationsRoute, adjustmentsRoute, disputesRoute, agingRoute, surchargesRoute, scheduledReportsRoute, productionRoute, reportRoute, reportListRoute, dashboardRoute, ...analyticsRoutes, analyticsOldRoute, discountsRoute, penaltiesRoute, chargesRoute, chargesTabRoute, masterDataTabRoute, helpRoute, helpArticleRoute,
    serviceRequestsRoute, jobOrdersRoute, jobOrderRoute, myJobsRoute, schedulesRoute, assetsRoute, assetRoute, interruptionsRoute,
    counterRoute, paymentsRoute, sessionsRoute, collectionsRoute,
  ]),
]);

const router = createRouter({ routeTree, defaultPreload: "intent" });

declare module "@tanstack/react-router" {
  interface Register {
    router: typeof router;
  }
}

export default router;

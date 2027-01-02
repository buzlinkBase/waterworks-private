import { createElement, type ReactNode } from "react";
import {
  AlertOutlined,
  ApartmentOutlined,
  CarryOutOutlined,
  ClusterOutlined,
  PauseCircleOutlined,
  SolutionOutlined,
  AuditOutlined,
  SwapOutlined,
  WarningOutlined,
  HourglassOutlined,
  BarChartOutlined,
  LineChartOutlined,
  PieChartOutlined,
  BankOutlined,
  CheckSquareOutlined,
  PercentageOutlined,
  WalletOutlined,
  CreditCardOutlined,
  CalendarOutlined,
  FileTextOutlined,
  ProfileOutlined,
  DashboardOutlined,
  DollarOutlined,
  EditOutlined,
  EnvironmentOutlined,
  FileSearchOutlined,
  GlobalOutlined,
  SafetyCertificateOutlined,
  UnorderedListOutlined,
  DatabaseOutlined,
  TeamOutlined,
  ToolOutlined,
  PhoneOutlined,
  MailOutlined,
  FundOutlined,
  ScheduleOutlined,
  SettingOutlined,
} from "@ant-design/icons";
import { REPORTS_EXPORT, REPORTS_VIEW } from "@/app/modules/analytics/constants/areas.const";
import { REPORT_SECTIONS, reportPath, REPORTS_PATH, SCHEDULED_PATH } from "@/app/modules/reports/report-pages.const";
import { APPROVE_PERMISSIONS } from "@/app/modules/approvals/models/approval.model";
import { JOB_EXECUTE, JOB_VIEW, MAINTENANCE_VIEW, REQUEST_VIEW } from "@/app/modules/maintenance/constants/permission.const";
import type { FeatureKey } from "@onepunch/core/constants/entitlement-keys.const";

/** A page that is also a step of getting a location running: "Next step" reads these. */
export interface NavGuide {
  /** The step's name. */
  title: string;
  description: string;
}

export interface NavItem {
  label: string;
  path: string;
  icon: ReactNode;
  /** The page it is opened from. It is not in the side menu, but the search finds it and it can be pinned. */
  under?: string;
  /** Shown when the user holds any of these permission codes. None: every signed-in user. */
  permission?: string[];
  /** Hidden while the company's plan doesn't include this feature. */
  feature?: FeatureKey;
  /** Set when the page is a step in setting up and running a location. */
  guide?: NavGuide;
}

export interface NavGroup {
  label: string;
  /** The collapsible group's icon in the side menu. */
  icon?: ReactNode;
  /** Its pages sit at the top of the menu instead of in a collapsible group. */
  flat?: boolean;
  items: NavItem[];
}

/**
 * Water Works' menu, in the order of the monthly work: consumers, read, bill, take payments, follow up, report.
 * Setup is at the bottom because it is rarely opened once a location runs, but its pages are still the first
 * steps (see `guide` and `guidedSteps`). Permission codes are the catalog's (`waterworks:Feature:Action`, see WaterWorksPermissionCatalog in TenantApi).
 */
export const WATERWORKS_NAV: NavGroup[] = [
  {
    label: "Start",
    flat: true,
    items: [
      // Listed only until the migration is declared complete (see main-layout).
      { label: "Migration", path: "/migration", icon: createElement(SwapOutlined), permission: ["waterworks:Data Import:Run", "waterworks:Location Settings:View"] },
      { label: "Dashboard", path: "/dashboard", icon: createElement(DashboardOutlined), permission: ["waterworks:Water Reports:View"] },
    ],
  },
  {
    label: "Consumers",
    icon: createElement(TeamOutlined),
    items: [
      { label: "Consumers", path: "/consumers", icon: createElement(TeamOutlined), permission: ["waterworks:Consumer:View"],
        guide: { title: "Bring in your consumers", description: "Import them, then their last readings and unpaid balances, and look them over." } },
      { label: "Map", path: "/map", icon: createElement(GlobalOutlined), permission: ["waterworks:Consumer:View"] },
      { label: "Meters", path: "/meters", icon: createElement(DashboardOutlined), permission: ["waterworks:Meter:View"] },
      { label: "New connections", path: "/applications", icon: createElement(PhoneOutlined), permission: ["waterworks:Service Application:View"] },
      { label: "Transfers", path: "/transfers", icon: createElement(EnvironmentOutlined), permission: ["waterworks:Service Application:View"] },
      { label: "Discount enrollments", path: "/discounts", icon: createElement(PercentageOutlined), permission: ["waterworks:Discount:View"] },
    ],
  },
  {
    label: "Readings",
    icon: createElement(EditOutlined),
    items: [
      { label: "Reading entry", path: "/readings/entry", icon: createElement(EditOutlined), permission: ["waterworks:Reading:Capture"],
        guide: { title: "Enter the readings", description: "Read each route, type the meters and press Enter. Warnings show as you type." } },
      { label: "Review readings", path: "/readings/review", icon: createElement(FileSearchOutlined), permission: ["waterworks:Reading:View"] },
      { label: "Water produced", path: "/production", icon: createElement(FundOutlined), permission: ["waterworks:Reading:View", "waterworks:Reading:Capture"] },
    ],
  },
  {
    label: "Billing",
    icon: createElement(ProfileOutlined),
    items: [
      { label: "Billing cycle", path: "/billing/cycle", icon: createElement(ProfileOutlined), permission: ["waterworks:Bill Run:View"],
        guide: { title: "Make the bills", description: "See each zone's progress, make the bills, check the proof list, then post and print." } },
      { label: "Bill runs", path: "/billing/runs", icon: createElement(FileTextOutlined), permission: ["waterworks:Bill Run:View"] },
      { label: "Adjustments", path: "/adjustments", icon: createElement(AuditOutlined), permission: ["waterworks:Adjustment:View"] },
      { label: "Bill disputes", path: "/disputes", icon: createElement(WarningOutlined), permission: ["waterworks:Dispute:View"] },
    ],
  },
  {
    label: "Payments",
    icon: createElement(WalletOutlined),
    items: [
      { label: "Cashier counter", path: "/cashiering/counter", icon: createElement(BankOutlined), permission: ["waterworks:Cashiering:Receive"],
        guide: { title: "Take payments", description: "Open your cash session, receive payments oldest bill first, and give the official receipt." } },
      { label: "Payments", path: "/cashiering/payments", icon: createElement(CreditCardOutlined), permission: ["waterworks:Cashiering:View"] },
      { label: "Cash sessions", path: "/cashiering/sessions", icon: createElement(WalletOutlined), permission: ["waterworks:Cashiering:View"] },
      { label: "Collections", path: "/cashiering/collections", icon: createElement(FileTextOutlined), permission: ["waterworks:Cashiering:Export"] },
      { label: "Deposits", path: "/deposits", icon: createElement(SafetyCertificateOutlined), permission: ["waterworks:Ledger:View"] },
    ],
  },
  {
    label: "Follow-up",
    icon: createElement(HourglassOutlined),
    items: [
      { label: "Aging", path: "/aging", icon: createElement(HourglassOutlined), permission: ["waterworks:Ledger:View"] },
      { label: "For disconnection", path: "/disconnections/due", icon: createElement(UnorderedListOutlined), permission: ["waterworks:Disconnection:Request"] },
      { label: "Disconnection orders", path: "/disconnections", icon: createElement(ScheduleOutlined), permission: ["waterworks:Disconnection:View"] },
    ],
  },
  {
    label: "Maintenance",
    icon: createElement(ToolOutlined),
    items: [
      { label: "Service requests", path: "/service-requests", icon: createElement(AlertOutlined), permission: [REQUEST_VIEW] },
      { label: "Job orders", path: "/job-orders", icon: createElement(ToolOutlined), permission: [JOB_VIEW] },
      { label: "My jobs", path: "/my-jobs", icon: createElement(SolutionOutlined), permission: [JOB_EXECUTE] },
      { label: "Schedules", path: "/maintenance/schedules", icon: createElement(CarryOutOutlined), permission: [MAINTENANCE_VIEW] },
      { label: "Assets", path: "/maintenance/assets", icon: createElement(ClusterOutlined), permission: [MAINTENANCE_VIEW] },
      { label: "Water interruptions", path: "/maintenance/interruptions", icon: createElement(PauseCircleOutlined), permission: [MAINTENANCE_VIEW] },
    ],
  },
  {
    label: "Reports",
    icon: createElement(BarChartOutlined),
    items: [
      { label: "All reports", path: REPORTS_PATH, icon: createElement(BarChartOutlined), permission: [REPORTS_VIEW] },
      ...REPORT_SECTIONS.flatMap((s) =>
        s.reports.map((r) => ({ label: r.label, path: reportPath(r.key), under: REPORTS_PATH, icon: createElement(FileTextOutlined), permission: [REPORTS_VIEW] })),
      ),
      { label: "Scheduled reports", path: SCHEDULED_PATH, icon: createElement(MailOutlined), permission: [REPORTS_EXPORT] },
    ],
  },
  {
    label: "Analytics",
    icon: createElement(LineChartOutlined),
    items: [
      { label: "Billing", path: "/analytics/billing", icon: createElement(ProfileOutlined), permission: [REPORTS_VIEW] },
      { label: "Collections", path: "/analytics/collections", icon: createElement(WalletOutlined), permission: [REPORTS_VIEW] },
      { label: "Receivables", path: "/analytics/receivables", icon: createElement(HourglassOutlined), permission: [REPORTS_VIEW] },
      { label: "Classifications", path: "/analytics/classifications", icon: createElement(PieChartOutlined), permission: [REPORTS_VIEW] },
      { label: "Water and readings", path: "/analytics/water", icon: createElement(DashboardOutlined), permission: [REPORTS_VIEW] },
      { label: "Service", path: "/analytics/service", icon: createElement(PhoneOutlined), permission: [REPORTS_VIEW] },
      { label: "Repairs", path: "/analytics/maintenance", icon: createElement(ToolOutlined), permission: [REPORTS_VIEW] },
      { label: "Corrections", path: "/analytics/corrections", icon: createElement(PercentageOutlined), permission: [REPORTS_VIEW] },
      { label: "Approvals", path: "/analytics/approvals", icon: createElement(AuditOutlined), permission: [REPORTS_VIEW] },
    ],
  },
  {
    label: "Approvals",
    icon: createElement(CheckSquareOutlined),
    items: [
      { label: "Inbox", path: "/approvals/inbox", icon: createElement(CheckSquareOutlined), permission: APPROVE_PERMISSIONS },
      { label: "Delegations", path: "/approvals/delegations", icon: createElement(SwapOutlined), permission: [...APPROVE_PERMISSIONS, "waterworks:Location Settings:View"] },
    ],
  },
  {
    label: "Setup",
    icon: createElement(DatabaseOutlined),
    items: [
      { label: "Structure", path: "/structure", icon: createElement(ApartmentOutlined), permission: ["waterworks:Structure:View"],
        guide: { title: "Set up the places", description: "Add your barangays, zones and the routes meter readers walk." } },
      { label: "Master data", path: "/master-data", icon: createElement(DatabaseOutlined), permission: ["waterworks:Master Data:View", MAINTENANCE_VIEW],
        guide: { title: "Check the lists", description: "Consumer classifications and meter brands. Rates will be set per classification." } },
      { label: "Rates", path: "/rates", icon: createElement(DollarOutlined), permission: ["waterworks:Rates:View"],
        guide: { title: "Set the rates", description: "The tariff per classification, from the date it takes effect. Try it with a consumption before the first bill." } },
      { label: "Charges", path: "/charges", icon: createElement(PercentageOutlined), permission: ["waterworks:Rates:View", "waterworks:Location Settings:View", "waterworks:Discount:View", "waterworks:Service Application:Manage"],
        guide: { title: "Set the charges (optional)", description: "Add-on charges, late-payment penalties, early payment incentives, discount types and connection fees. Name them your way and try a bill before saving." } },
      { label: "Billing periods", path: "/periods", icon: createElement(CalendarOutlined), permission: ["waterworks:Billing Schedule:View"],
        guide: { title: "Plan the month", description: "Add the billing period and set the reading, bill, due and penalty dates of each zone." } },
      { label: "Approval workflows", path: "/approvals/workflows", icon: createElement(ToolOutlined), permission: ["waterworks:Location Settings:View"] },
      { label: "Settings", path: "/settings", icon: createElement(SettingOutlined), permission: ["waterworks:Location Settings:View"],
        guide: { title: "Check the settings", description: "The lines printed on every bill, and the rules for disputes, aging, disconnection, transfers, repairs and approvals." } },
    ],
  },
];

/** The group that is done first though it is listed last. */
const SETUP_GROUP = "Setup";

/** The pages that are steps, in the order they are done: setup, then the rest in menu order. */
export function guidedSteps(): (NavItem & { guide: NavGuide; number: number })[] {
  const groups = [...WATERWORKS_NAV.filter((g) => g.label === SETUP_GROUP), ...WATERWORKS_NAV.filter((g) => g.label !== SETUP_GROUP)];
  return groups.flatMap((g) => g.items).filter((i): i is NavItem & { guide: NavGuide } => !!i.guide).map((item, index) => ({ ...item, number: index + 1 }));
}

/** The step after the one at `path` that the caller may open, or undefined at the end of the road. */
export function nextGuidedStep(
  path: string,
  canSee: (item: NavItem) => boolean,
): (NavItem & { guide: NavGuide; number: number }) | undefined {
  const steps = guidedSteps();
  const at = steps.findIndex((s) => path === s.path || path.startsWith(`${s.path}/`));
  if (at < 0) return undefined;
  return steps.slice(at + 1).find(canSee);
}

/** Whether the caller may see a menu item. */
export function canSeeNavItem(
  item: NavItem,
  holdsAny: (...codes: string[]) => boolean,
  planIncludes: (feature: FeatureKey) => boolean = () => true,
): boolean {
  if (item.feature && !planIncludes(item.feature)) return false;
  if (item.permission && item.permission.length > 0) return holdsAny(...item.permission);
  return true;
}

/** Also opened from the gear in the header, as in HRIS. */
export const SETTINGS_PATH = "/settings";

export function findNavItem(pathname: string): NavItem | undefined {
  return WATERWORKS_NAV.flatMap((g) => g.items)
    .filter((i) => pathname === i.path || pathname.startsWith(`${i.path}/`))
    .sort((a, b) => b.path.length - a.path.length)[0];
}

export function findNavGroup(item: NavItem | undefined): NavGroup | undefined {
  return item ? WATERWORKS_NAV.find((g) => g.items.includes(item)) : undefined;
}

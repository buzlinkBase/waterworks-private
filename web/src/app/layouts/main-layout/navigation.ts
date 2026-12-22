import { createElement, type ReactNode } from "react";
import {
  ApartmentOutlined,
  AuditOutlined,
  SwapOutlined,
  WarningOutlined,
  HourglassOutlined,
  BarChartOutlined,
  LineChartOutlined,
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
  FileSearchOutlined,
  DatabaseOutlined,
  HomeOutlined,
  TeamOutlined,
  UploadOutlined,
  ToolOutlined,
  PhoneOutlined,
  ScheduleOutlined,
} from "@ant-design/icons";
import { APPROVE_PERMISSIONS } from "@/app/modules/approvals/models/approval.model";
import type { FeatureKey } from "@onepunch/core/constants/entitlement-keys.const";

/** A page that is also a step of getting a location running: the Home checklist and "Next step" read these. */
export interface NavGuide {
  /** The step's name on the Home checklist. */
  title: string;
  description: string;
  /** The setup checklist entry (from the API) that says whether the step is done. */
  checklistKey?: string;
}

export interface NavItem {
  label: string;
  path: string;
  icon: ReactNode;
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
 * Water Works' menu, in the order a location is set up and run: set up, bring in the consumers, read, bill, take
 * payments, follow up, report. The groups are numbered and so are the pages that are steps (see `guide`); the Home
 * checklist and the "Next step" button read this same list, so they can never disagree with the menu. Permission
 * codes are the catalog's (`waterworks:Feature:Action`, see WaterWorksPermissionCatalog in TenantApi).
 */
export const WATERWORKS_NAV: NavGroup[] = [
  {
    label: "Home",
    flat: true,
    items: [
      { label: "Home", path: "/home", icon: createElement(HomeOutlined) },
      { label: "Dashboard", path: "/dashboard", icon: createElement(DashboardOutlined), permission: ["waterworks:Water Reports:View"] },
    ],
  },
  {
    label: "1 · Setup",
    icon: createElement(DatabaseOutlined),
    items: [
      { label: "Structure", path: "/structure", icon: createElement(ApartmentOutlined), permission: ["waterworks:Structure:View"],
        guide: { title: "Set up the places", description: "Add your barangays, zones and the routes meter readers walk.", checklistKey: "structure" } },
      { label: "Master data", path: "/master-data", icon: createElement(DatabaseOutlined), permission: ["waterworks:Master Data:View"],
        guide: { title: "Check the lists", description: "Consumer classifications and meter brands. Rates will be set per classification." } },
      { label: "Rates", path: "/rates", icon: createElement(DollarOutlined), permission: ["waterworks:Rates:View"],
        guide: { title: "Set the rates", description: "The tariff per classification, from the date it takes effect. Try it with a consumption before the first bill.", checklistKey: "rates" } },
      { label: "Charges", path: "/charges", icon: createElement(PercentageOutlined), permission: ["waterworks:Rates:View", "waterworks:Location Settings:View", "waterworks:Discount:View"],
        guide: { title: "Set the charges (optional)", description: "Add-on charges, late-payment penalties and discount types. Name them your way and try a bill before saving.", checklistKey: "charges" } },
      { label: "Billing periods", path: "/periods", icon: createElement(CalendarOutlined), permission: ["waterworks:Billing Schedule:View"],
        guide: { title: "Plan the month", description: "Add the billing period and set the reading, bill, due and penalty dates of each zone.", checklistKey: "periods" } },
      { label: "Bill layout", path: "/billing/layout", icon: createElement(AuditOutlined), permission: ["waterworks:Location Settings:View"],
        guide: { title: "Choose what the bill says", description: "The header and footer lines printed on every bill." } },
      { label: "Approval workflows", path: "/approvals/workflows", icon: createElement(ToolOutlined), permission: ["waterworks:Location Settings:View"] },
    ],
  },
  {
    label: "2 · Consumers",
    icon: createElement(TeamOutlined),
    items: [
      { label: "Import", path: "/import", icon: createElement(UploadOutlined), permission: ["waterworks:Data Import:Run"],
        guide: { title: "Bring in your consumers", description: "Import them with their meters and opening balances from a spreadsheet.", checklistKey: "consumers" } },
      { label: "Consumers", path: "/consumers", icon: createElement(TeamOutlined), permission: ["waterworks:Consumer:View"],
        guide: { title: "Look them over", description: "Search the consumers, open one to see its meter and ledger." } },
      { label: "Meters", path: "/meters", icon: createElement(DashboardOutlined), permission: ["waterworks:Meter:View"] },
      { label: "New connections", path: "/applications", icon: createElement(PhoneOutlined), permission: ["waterworks:Service Application:View"],
        guide: { title: "Connection fees (optional)", description: "Fees and deposits charged to new connections.", checklistKey: "fees" } },
      { label: "Discount enrollments", path: "/discounts", icon: createElement(PercentageOutlined), permission: ["waterworks:Discount:View"] },
    ],
  },
  {
    label: "3 · Readings",
    icon: createElement(EditOutlined),
    items: [
      { label: "Reading entry", path: "/readings/entry", icon: createElement(EditOutlined), permission: ["waterworks:Reading:Capture"],
        guide: { title: "Enter the readings", description: "Read each route, type the meters and press Enter. Warnings show as you type." } },
      { label: "Review readings", path: "/readings/review", icon: createElement(FileSearchOutlined), permission: ["waterworks:Reading:View"] },
    ],
  },
  {
    label: "4 · Billing",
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
    label: "5 · Payments",
    icon: createElement(WalletOutlined),
    items: [
      { label: "Cashier counter", path: "/cashiering/counter", icon: createElement(BankOutlined), permission: ["waterworks:Cashiering:Receive"],
        guide: { title: "Take payments", description: "Open your cash session, receive payments oldest bill first, and give the official receipt." } },
      { label: "Payments", path: "/cashiering/payments", icon: createElement(CreditCardOutlined), permission: ["waterworks:Cashiering:View"] },
      { label: "Cash sessions", path: "/cashiering/sessions", icon: createElement(WalletOutlined), permission: ["waterworks:Cashiering:View"] },
      { label: "Collections", path: "/cashiering/collections", icon: createElement(FileTextOutlined), permission: ["waterworks:Cashiering:Export"] },
    ],
  },
  {
    label: "6 · Follow-up",
    icon: createElement(HourglassOutlined),
    items: [
      { label: "Aging", path: "/aging", icon: createElement(HourglassOutlined), permission: ["waterworks:Ledger:View"] },
      { label: "Disconnection", path: "/disconnections", icon: createElement(ScheduleOutlined), permission: ["waterworks:Disconnection:View"],
        guide: { title: "Disconnection rules (optional)", description: "Notice period, no-disconnect days and the reconnection fee.", checklistKey: "disconnection" } },
    ],
  },
  {
    label: "7 · Reports",
    icon: createElement(BarChartOutlined),
    items: [
      { label: "Analytics", path: "/analytics", icon: createElement(LineChartOutlined), permission: ["waterworks:Water Reports:View"] },
      { label: "Reports", path: "/reports", icon: createElement(BarChartOutlined), permission: ["waterworks:Water Reports:View"] },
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
];

/** The pages that are steps, in the order they are done. */
export function guidedSteps(): (NavItem & { guide: NavGuide; number: number })[] {
  return WATERWORKS_NAV.flatMap((g) => g.items).filter((i): i is NavItem & { guide: NavGuide } => !!i.guide).map((item, index) => ({ ...item, number: index + 1 }));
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

export function findNavItem(pathname: string): NavItem | undefined {
  return WATERWORKS_NAV.flatMap((g) => g.items)
    .filter((i) => pathname === i.path || pathname.startsWith(`${i.path}/`))
    .sort((a, b) => b.path.length - a.path.length)[0];
}

export function findNavGroup(item: NavItem | undefined): NavGroup | undefined {
  return item ? WATERWORKS_NAV.find((g) => g.items.includes(item)) : undefined;
}

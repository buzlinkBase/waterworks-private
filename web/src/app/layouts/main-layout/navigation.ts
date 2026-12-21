import { createElement, type ReactNode } from "react";
import {
  ApartmentOutlined,
  AuditOutlined,
  SwapOutlined,
  WarningOutlined,
  HourglassOutlined,
  BarChartOutlined,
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
} from "@ant-design/icons";
import { APPROVE_PERMISSIONS } from "@/app/modules/approvals/models/approval.model";
import type { FeatureKey } from "@onepunch/core/constants/entitlement-keys.const";

export interface NavItem {
  label: string;
  path: string;
  icon: ReactNode;
  /** Shown when the user holds any of these permission codes. None: every signed-in user. */
  permission?: string[];
  /** Hidden while the company's plan doesn't include this feature. */
  feature?: FeatureKey;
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
 * Water Works' menu, in order. Permission codes are the catalog's (`waterworks:Feature:Action`, see
 * WaterWorksPermissionCatalog in TenantApi). Later phases add their groups here: Setup, Consumers,
 * Readings, Billing, Payments, Reports.
 */
export const WATERWORKS_NAV: NavGroup[] = [
  {
    label: "Home",
    flat: true,
    items: [{ label: "Home", path: "/home", icon: createElement(HomeOutlined) }],
  },
  {
    label: "Consumers",
    icon: createElement(TeamOutlined),
    items: [
      { label: "Consumers", path: "/consumers", icon: createElement(TeamOutlined), permission: ["waterworks:Consumer:View"] },
      { label: "Disconnection", path: "/disconnections", icon: createElement(DashboardOutlined), permission: ["waterworks:Disconnection:View"] },
      { label: "New connections", path: "/applications", icon: createElement(UploadOutlined), permission: ["waterworks:Service Application:View"] },
      { label: "Discounts", path: "/discounts", icon: createElement(PercentageOutlined), permission: ["waterworks:Discount:View"] },
      { label: "Meters", path: "/meters", icon: createElement(DashboardOutlined), permission: ["waterworks:Meter:View"] },
      { label: "Import", path: "/import", icon: createElement(UploadOutlined), permission: ["waterworks:Data Import:Run"] },
    ],
  },
  {
    label: "Readings",
    icon: createElement(EditOutlined),
    items: [
      { label: "Reading entry", path: "/readings/entry", icon: createElement(EditOutlined), permission: ["waterworks:Reading:Capture"] },
      { label: "Review readings", path: "/readings/review", icon: createElement(FileSearchOutlined), permission: ["waterworks:Reading:View"] },
    ],
  },
  {
    label: "Billing",
    icon: createElement(DollarOutlined),
    items: [
      { label: "Billing cycle", path: "/billing/cycle", icon: createElement(ProfileOutlined), permission: ["waterworks:Bill Run:View"] },
      { label: "Bill runs", path: "/billing/runs", icon: createElement(FileTextOutlined), permission: ["waterworks:Bill Run:View"] },
      { label: "Adjustments", path: "/adjustments", icon: createElement(AuditOutlined), permission: ["waterworks:Adjustment:View"] },
      { label: "Bill disputes", path: "/disputes", icon: createElement(WarningOutlined), permission: ["waterworks:Dispute:View"] },
      { label: "Aging", path: "/aging", icon: createElement(HourglassOutlined), permission: ["waterworks:Ledger:View"] },
      { label: "Billing periods", path: "/periods", icon: createElement(CalendarOutlined), permission: ["waterworks:Billing Schedule:View"] },
      { label: "Surcharges", path: "/surcharges", icon: createElement(DollarOutlined), permission: ["waterworks:Rates:View"] },
      { label: "Rates", path: "/rates", icon: createElement(DollarOutlined), permission: ["waterworks:Rates:View"] },
    ],
  },
  {
    label: "Payments",
    icon: createElement(WalletOutlined),
    items: [
      { label: "Cashier counter", path: "/cashiering/counter", icon: createElement(BankOutlined), permission: ["waterworks:Cashiering:Receive"] },
      { label: "Payments", path: "/cashiering/payments", icon: createElement(CreditCardOutlined), permission: ["waterworks:Cashiering:View"] },
      { label: "Cash sessions", path: "/cashiering/sessions", icon: createElement(WalletOutlined), permission: ["waterworks:Cashiering:View"] },
      { label: "Collections", path: "/cashiering/collections", icon: createElement(FileTextOutlined), permission: ["waterworks:Cashiering:Export"] },
    ],
  },
  {
    label: "Reports",
    icon: createElement(BarChartOutlined),
    items: [
      { label: "Reports", path: "/reports", icon: createElement(BarChartOutlined), permission: ["waterworks:Water Reports:View"] },
    ],
  },
  {
    label: "Approvals",
    icon: createElement(CheckSquareOutlined),
    items: [
      { label: "Inbox", path: "/approvals/inbox", icon: createElement(CheckSquareOutlined), permission: APPROVE_PERMISSIONS },
      { label: "Workflows", path: "/approvals/workflows", icon: createElement(AuditOutlined), permission: ["waterworks:Location Settings:View"] },
      { label: "Delegations", path: "/approvals/delegations", icon: createElement(SwapOutlined), permission: [...APPROVE_PERMISSIONS, "waterworks:Location Settings:View"] },
    ],
  },
  {
    label: "Setup",
    icon: createElement(DatabaseOutlined),
    items: [
      { label: "Structure", path: "/structure", icon: createElement(ApartmentOutlined), permission: ["waterworks:Structure:View"] },
      { label: "Master data", path: "/master-data", icon: createElement(DatabaseOutlined), permission: ["waterworks:Master Data:View"] },
      { label: "Penalties", path: "/penalties", icon: createElement(PercentageOutlined), permission: ["waterworks:Location Settings:View"] },
      { label: "Bill layout", path: "/billing/layout", icon: createElement(AuditOutlined), permission: ["waterworks:Location Settings:View"] },
    ],
  },
];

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

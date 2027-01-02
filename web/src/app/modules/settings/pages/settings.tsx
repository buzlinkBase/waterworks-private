import type { ReactNode } from "react";
import { useNavigate, useParams } from "@tanstack/react-router";
import { SectionNav, type SectionNavGroup } from "@onepunch/ui/components/section-nav/section-nav";
import { useIsMobile } from "@onepunch/ui/hooks/use-is-mobile";
import { PageHeader } from "@/shared/components/page-header";
import { AgingSettings } from "../components/aging-settings";
import { ApprovalSettings } from "../components/approval-settings";
import { BillLayoutSettings } from "../components/bill-layout-settings";
import { CatchUpSettings } from "../components/catch-up-settings";
import { DevelopmentSettings } from "../components/development-settings";
import { DisconnectionSettings } from "../components/disconnection-settings";
import { DisputeSettings } from "../components/dispute-settings";
import { MaintenanceSettings } from "../components/maintenance-settings";
import { TransferSettings } from "../components/transfer-settings";
import type { SettingsSection } from "../models/settings.model";

const GROUPS: SectionNavGroup[] = [
  { title: "Billing", items: [{ key: "bill-layout", label: "Bill layout" }, { key: "unbilled", label: "Unbilled months" }, { key: "disputes", label: "Bill disputes" }] },
  { title: "Follow-up", items: [{ key: "aging", label: "Aging" }, { key: "disconnection", label: "Disconnection" }] },
  { title: "Service", items: [{ key: "transfers", label: "Transfers" }, { key: "repairs", label: "Repairs" }] },
  { title: "Approvals", items: [{ key: "approvals", label: "Approvals" }] },
  // Only on a developer's own copy (vite dev server), never in a build.
  ...(import.meta.env.DEV ? [{ title: "Development", items: [{ key: "development", label: "Purge and reseed" }] }] : []),
];
const PANES: Partial<Record<SettingsSection, ReactNode>> = {
  "bill-layout": <BillLayoutSettings />,
  unbilled: <CatchUpSettings />,
  disputes: <DisputeSettings />,
  aging: <AgingSettings />,
  disconnection: <DisconnectionSettings />,
  transfers: <TransferSettings />,
  repairs: <MaintenanceSettings />,
  approvals: <ApprovalSettings />,
  ...(import.meta.env.DEV ? { development: <DevelopmentSettings /> } : {}),
};

/** The location's rules, a section each, laid out like Company Settings. Each section has its own address. */
export default function Settings() {
  const navigate = useNavigate();
  const isMobile = useIsMobile();
  const { section } = useParams({ strict: false }) as { section?: string };
  const active: SettingsSection = section && section in PANES ? (section as SettingsSection) : "bill-layout";
  return (
    <>
      <PageHeader title="Settings" subtitle="What the bill says and the rules this location works by." />
      <div className="flex flex-col gap-4 md:flex-row md:items-start">
        <SectionNav groups={GROUPS} active={active} isMobile={isMobile} onChange={(key) => void navigate({ to: "/settings/$section", params: { section: key } })} />
        <div className="min-w-0 flex-1">{PANES[active]}</div>
      </div>
    </>
  );
}

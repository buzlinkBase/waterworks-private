import type { ReactNode } from "react";
import { useNavigate, useParams } from "@tanstack/react-router";
import { SectionNav, type SectionNavGroup } from "@onepunch/ui/components/section-nav/section-nav";
import { useIsMobile } from "@onepunch/ui/hooks/use-is-mobile";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { usePurgeEnabled } from "@/app/modules/location/hooks/use-location-queries";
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
import { SETTINGS_EDIT, type SettingsSection } from "../models/settings.model";

const GROUPS: SectionNavGroup[] = [
  { title: "Billing", items: [{ key: "bill-layout", label: "Bill layout" }, { key: "unbilled", label: "Unbilled months" }, { key: "disputes", label: "Bill disputes" }] },
  { title: "Follow-up", items: [{ key: "aging", label: "Aging" }, { key: "disconnection", label: "Disconnection" }] },
  { title: "Service", items: [{ key: "transfers", label: "Transfers" }, { key: "repairs", label: "Repairs" }] },
  { title: "Approvals", items: [{ key: "approvals", label: "Approvals" }] },
];
const DEVELOPMENT_GROUP: SectionNavGroup = { title: "Development", items: [{ key: "development", label: "Purge and reseed" }] };
const PANES: Partial<Record<SettingsSection, ReactNode>> = {
  "bill-layout": <BillLayoutSettings />,
  unbilled: <CatchUpSettings />,
  disputes: <DisputeSettings />,
  aging: <AgingSettings />,
  disconnection: <DisconnectionSettings />,
  transfers: <TransferSettings />,
  repairs: <MaintenanceSettings />,
  approvals: <ApprovalSettings />,
  development: <DevelopmentSettings />,
};

/** The location's rules, a section each, laid out like Company Settings. Each section has its own address. */
export default function Settings() {
  const navigate = useNavigate();
  const isMobile = useIsMobile();
  const { section } = useParams({ strict: false }) as { section?: string };
  const purge = usePurgeEnabled(useHasPermission(SETTINGS_EDIT));
  const active: SettingsSection = section && section in PANES && (section !== "development" || purge) ? (section as SettingsSection) : "bill-layout";
  return (
    <>
      <PageHeader title="Settings" subtitle="What the bill says and the rules this location works by." />
      <div className="flex flex-col gap-4 md:flex-row md:items-start">
        <SectionNav groups={purge ? [...GROUPS, DEVELOPMENT_GROUP] : GROUPS} active={active} isMobile={isMobile} onChange={(key) => void navigate({ to: "/settings/$section", params: { section: key } })} />
        <div className="min-w-0 flex-1">{PANES[active]}</div>
      </div>
    </>
  );
}

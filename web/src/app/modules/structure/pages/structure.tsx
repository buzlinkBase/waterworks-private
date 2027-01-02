import type { ReactNode } from "react";
import { Card } from "antd";
import { useNavigate, useParams } from "@tanstack/react-router";
import { PageHeader } from "@/shared/components/page-header";
import { SectionLayout } from "@/shared/components/section-layout";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { BarangayTab } from "../components/barangay-tab";
import { RouteTab } from "../components/route-tab";
import { ZoneTab } from "../components/zone-tab";

const GROUPS = [
  { title: "Places", items: [{ key: "barangays", label: "Barangays" }, { key: "zones", label: "Zones" }, { key: "routes", label: "Routes" }] },
];
const PANES: Record<string, ReactNode> = {
  barangays: <Card size="small" title="Barangays"><BarangayTab /></Card>,
  zones: <Card size="small" title="Zones"><ZoneTab /></Card>,
  routes: <Card size="small" title="Routes"><RouteTab /></Card>,
};

export default function Structure() {
  const navigate = useNavigate();
  const { tab } = useParams({ strict: false }) as { tab?: string };
  const active = tab && tab in PANES ? tab : "barangays";
  return (
    <>
      <PageHeader
        title="Structure"
        subtitle="Barangays, their zones, and the routes meter readers walk. Consumers belong to a route."
        actions={<ImportButton kinds={["structure"]} />}
      />
      <SectionLayout groups={GROUPS} panes={PANES} active={active} onChange={(key) => void navigate({ to: "/structure/$tab", params: { tab: key } })} />
    </>
  );
}

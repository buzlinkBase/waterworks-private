import { useState } from "react";
import { Card } from "antd";
import { PageHeader } from "@/shared/components/page-header";
import { SectionLayout } from "@/shared/components/section-layout";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { BarangayTab } from "../components/barangay-tab";
import { RouteTab } from "../components/route-tab";
import { ZoneTab } from "../components/zone-tab";

const GROUPS = [
  { title: "Places", items: [{ key: "barangays", label: "Barangays" }, { key: "zones", label: "Zones" }, { key: "routes", label: "Routes" }] },
];
const PANES = {
  barangays: <Card size="small" title="Barangays"><BarangayTab /></Card>,
  zones: <Card size="small" title="Zones"><ZoneTab /></Card>,
  routes: <Card size="small" title="Routes"><RouteTab /></Card>,
};

export default function Structure() {
  const [active, setActive] = useState("barangays");
  return (
    <>
      <PageHeader
        title="Structure"
        subtitle="Barangays, their zones, and the routes meter readers walk. Consumers belong to a route."
        actions={<ImportButton kinds={["structure"]} />}
      />
      <SectionLayout groups={GROUPS} panes={PANES} active={active} onChange={setActive} />
    </>
  );
}

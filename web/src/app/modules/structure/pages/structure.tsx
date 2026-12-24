import { Card, Tabs } from "antd";
import { PageHeader } from "@/shared/components/page-header";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { BarangayTab } from "../components/barangay-tab";
import { RouteTab } from "../components/route-tab";
import { ZoneTab } from "../components/zone-tab";

export default function Structure() {
  return (
    <>
      <PageHeader
        title="Structure"
        subtitle="Barangays, their zones, and the routes meter readers walk. Consumers belong to a route."
        actions={<ImportButton kinds={["structure"]} />}
      />
      <Card>
        <Tabs
          items={[
            { key: "barangays", label: "Barangays", children: <BarangayTab /> },
            { key: "zones", label: "Zones", children: <ZoneTab /> },
            { key: "routes", label: "Routes", children: <RouteTab /> },
          ]}
        />
      </Card>
    </>
  );
}

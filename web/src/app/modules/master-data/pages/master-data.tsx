import { Card, Tabs } from "antd";
import { PageHeader } from "@/shared/components/page-header";
import { ClassificationTab } from "../components/classification-tab";
import { MeterBrandTab } from "../components/meter-brand-tab";

export default function MasterData() {
  return (
    <>
      <PageHeader
        title="Master data"
        subtitle="The lists consumers and meters choose from. A row that is no longer used is made inactive, never deleted."
      />
      <Card>
        <Tabs
          items={[
            { key: "classifications", label: "Classifications", children: <ClassificationTab /> },
            { key: "meter-brands", label: "Meter brands", children: <MeterBrandTab /> },
          ]}
        />
      </Card>
    </>
  );
}

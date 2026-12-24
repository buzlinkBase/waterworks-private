import { Card, Tabs } from "antd";
import { PageHeader } from "@/shared/components/page-header";
import { ClassificationTab } from "../components/classification-tab";
import { MeterBrandTab } from "../components/meter-brand-tab";
import { PaymentAppTab } from "../components/payment-app-tab";

export default function MasterData() {
  return (
    <>
      <PageHeader
        title="Master data"
        subtitle="The lists consumers, meters and payments choose from. A row that is no longer used is made inactive, never deleted."
      />
      <Card>
        <Tabs
          items={[
            { key: "classifications", label: "Classifications", children: <ClassificationTab /> },
            { key: "meter-brands", label: "Meter brands", children: <MeterBrandTab /> },
            { key: "payment-apps", label: "Payment apps", children: <PaymentAppTab /> },
          ]}
        />
      </Card>
    </>
  );
}

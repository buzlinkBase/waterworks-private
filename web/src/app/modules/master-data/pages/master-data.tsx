import { Card, Tabs } from "antd";
import { useNavigate, useParams } from "@tanstack/react-router";
import { PageHeader } from "@/shared/components/page-header";
import { ClassificationTab } from "../components/classification-tab";
import { FeeTypeTab } from "../components/fee-type-tab";
import { MeterBrandTab } from "../components/meter-brand-tab";
import { PaymentAppTab } from "../components/payment-app-tab";

const TABS = [
  { key: "classifications", label: "Classifications", children: <ClassificationTab /> },
  { key: "meter-brands", label: "Meter brands", children: <MeterBrandTab /> },
  { key: "payment-apps", label: "Payment apps", children: <PaymentAppTab /> },
  { key: "fee-types", label: "Fee types", children: <FeeTypeTab /> },
];

export default function MasterData() {
  const navigate = useNavigate();
  const { tab } = useParams({ strict: false }) as { tab?: string };
  const active = TABS.find((t) => t.key === tab)?.key ?? TABS[0].key;

  return (
    <>
      <PageHeader
        title="Master data"
        subtitle="The lists consumers, meters, payments and connection fees choose from. A row that is no longer used is made inactive, never deleted."
      />
      <Card>
        <Tabs activeKey={active} items={TABS} onChange={(key) => void navigate({ to: "/master-data/$tab", params: { tab: key } })} />
      </Card>
    </>
  );
}

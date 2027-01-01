import type { ReactNode } from "react";
import { Card } from "antd";
import { useNavigate, useParams } from "@tanstack/react-router";
import { PageHeader } from "@/shared/components/page-header";
import { SectionLayout } from "@/shared/components/section-layout";
import { ClassificationTab } from "../components/classification-tab";
import { FeeTypeTab } from "../components/fee-type-tab";
import { MeterBrandTab } from "../components/meter-brand-tab";
import { PaymentAppTab } from "../components/payment-app-tab";

const GROUPS = [
  { title: "Consumers", items: [{ key: "classifications", label: "Classifications" }, { key: "meter-brands", label: "Meter brands" }] },
  { title: "Payments and fees", items: [{ key: "payment-apps", label: "Payment apps" }, { key: "fee-types", label: "Fee types" }] },
];
const PANES: Record<string, ReactNode> = {
  classifications: <Card size="small" title="Classifications"><ClassificationTab /></Card>,
  "meter-brands": <Card size="small" title="Meter brands"><MeterBrandTab /></Card>,
  "payment-apps": <Card size="small" title="Payment apps"><PaymentAppTab /></Card>,
  "fee-types": <Card size="small" title="Fee types"><FeeTypeTab /></Card>,
};

export default function MasterData() {
  const navigate = useNavigate();
  const { tab } = useParams({ strict: false }) as { tab?: string };
  const active = tab && tab in PANES ? tab : "classifications";

  return (
    <>
      <PageHeader
        title="Master data"
        subtitle="The lists consumers, meters, payments and connection fees choose from. A row that is no longer used is made inactive, never deleted."
      />
      <SectionLayout groups={GROUPS} panes={PANES} active={active} onChange={(key) => void navigate({ to: "/master-data/$tab", params: { tab: key } })} />
    </>
  );
}

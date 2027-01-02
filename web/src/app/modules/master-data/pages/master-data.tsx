import type { ReactNode } from "react";
import { Card } from "antd";
import { useNavigate, useParams } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { CrewTab } from "@/app/modules/maintenance/components/crew-tab";
import { MaterialTab } from "@/app/modules/maintenance/components/material-tab";
import { ProblemTypeTab } from "@/app/modules/maintenance/components/problem-type-tab";
import { MAINTENANCE_VIEW } from "@/app/modules/maintenance/constants/permission.const";
import { PageHeader } from "@/shared/components/page-header";
import { SectionLayout } from "@/shared/components/section-layout";
import { ClassificationTab } from "../components/classification-tab";
import { FeeTypeTab } from "../components/fee-type-tab";
import { MeterBrandTab } from "../components/meter-brand-tab";
import { PaymentAppTab } from "../components/payment-app-tab";

const GROUPS = [
  { title: "Consumers", permission: "waterworks:Master Data:View", items: [{ key: "classifications", label: "Classifications" }, { key: "meter-brands", label: "Meter brands" }] },
  { title: "Payments and fees", permission: "waterworks:Master Data:View", items: [{ key: "payment-apps", label: "Payment apps" }, { key: "fee-types", label: "Fee types" }] },
  { title: "Repairs", permission: MAINTENANCE_VIEW, items: [{ key: "problem-types", label: "Problem types" }, { key: "materials", label: "Materials" }, { key: "crews", label: "Crews" }] },
];
const PANES: Record<string, ReactNode> = {
  classifications: <Card size="small" title="Classifications"><ClassificationTab /></Card>,
  "meter-brands": <Card size="small" title="Meter brands"><MeterBrandTab /></Card>,
  "payment-apps": <Card size="small" title="Payment apps"><PaymentAppTab /></Card>,
  "fee-types": <Card size="small" title="Fee types"><FeeTypeTab /></Card>,
  "problem-types": <Card size="small" title="Problem types"><ProblemTypeTab /></Card>,
  materials: <Card size="small" title="Materials"><MaterialTab /></Card>,
  crews: <Card size="small" title="Crews"><CrewTab /></Card>,
};

export default function MasterData() {
  const navigate = useNavigate();
  const { tab } = useParams({ strict: false }) as { tab?: string };
  const held: Record<string, boolean> = { "waterworks:Master Data:View": useHasPermission("waterworks:Master Data:View"), [MAINTENANCE_VIEW]: useHasPermission(MAINTENANCE_VIEW) };
  const groups = GROUPS.filter((g) => held[g.permission]);
  const keys = groups.flatMap((g) => g.items.map((i) => i.key));
  const active = tab && keys.includes(tab) ? tab : keys[0];

  return (
    <>
      <PageHeader
        title="Master data"
        subtitle="The lists consumers, meters, payments, connection fees and repairs choose from. A row that is no longer used is made inactive, never deleted."
      />
      <SectionLayout groups={groups} panes={PANES} active={active} onChange={(key) => void navigate({ to: "/master-data/$tab", params: { tab: key } })} />
    </>
  );
}

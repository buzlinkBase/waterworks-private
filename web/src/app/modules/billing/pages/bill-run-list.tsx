import { useState } from "react";
import { Card, Select, Tag } from "antd";
import { useNavigate } from "@tanstack/react-router";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { usePeriods } from "@/app/modules/periods/hooks/use-period-queries";
import { SCOPE_LABEL, STATUS_COLOR } from "../constants/label.const";
import { useRuns } from "../hooks/use-billing-queries";
import type { RunSummary } from "../models/billing.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

export default function BillRunList() {
  const navigate = useNavigate();
  const currency = useCurrency();
  const { data: periods } = usePeriods();
  const [periodId, setPeriodId] = useState<string | undefined>();
  const { data, isLoading } = useRuns(periodId);

  return (
    <>
      <PageHeader title="Bill runs" subtitle="Every set of bills made, by period and place, and how far each got: draft, posted or released." />
      <Card>
        <Select allowClear placeholder="All periods" className="mb-4 w-56" value={periodId} onChange={setPeriodId}
          options={(periods ?? []).map((p) => ({ value: p.id, label: p.name }))} />
        <FitTable<RunSummary>
          rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 25, hideOnSinglePage: true }}
          locale={{ emptyText: "No bills made yet. Start from the Billing cycle." }}
          onRow={(run) => ({ onClick: () => navigate({ to: "/billing/runs/$id", params: { id: run.id } }), className: "cursor-pointer" })}
          columns={[
            { title: "Period", dataIndex: "periodName" },
            { title: "Place", key: "place", render: (_, r) => (r.scope === "Location" ? SCOPE_LABEL.Location : `${SCOPE_LABEL[r.scope]}: ${r.scopeName}`) },
            { title: "Status", dataIndex: "status", render: (v: RunSummary["status"]) => <Tag color={STATUS_COLOR[v]}>{v}</Tag> },
            { title: "Bills", key: "bills", align: "right", render: (_, r) => r.drafts + r.posted + r.released },
            { title: "Not billed", dataIndex: "exceptions", align: "right", render: (v: number) => (v > 0 ? <Tag color="red">{v}</Tag> : "—") },
            { title: "Charges", dataIndex: "totalCharges", align: "right", render: (v: number) => formatMoney(v, currency) },
            { title: "Total due", dataIndex: "totalDue", align: "right", render: (v: number) => formatMoney(v, currency) },
            { title: "Advance left", dataIndex: "advanceLeft", align: "right", render: (v: number) => (v > 0 ? formatMoney(v, currency) : "—") },
            { title: "Made", dataIndex: "generatedAt", render: (v: string) => new Date(v).toLocaleString() },
          ]}
        />
      </Card>
    </>
  );
}

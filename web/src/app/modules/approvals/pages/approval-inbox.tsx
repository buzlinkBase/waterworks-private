import { Card, Tag } from "antd";
import { Link } from "@tanstack/react-router";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useInbox } from "../hooks/use-approval-queries";
import type { ApprovalItem } from "../models/approval.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

function waiting(hours: number): string {
  if (hours < 1) return "Just now";
  if (hours < 48) return `${hours} hour${hours === 1 ? "" : "s"}`;
  return `${Math.floor(hours / 24)} days`;
}

export default function ApprovalInbox() {
  const currency = useCurrency();
  const { data, isLoading } = useInbox();
  return (
    <>
      <PageHeader title="Approvals inbox" subtitle="What is waiting for you to decide: memos, and discount applications. Requests you made yourself are not shown; someone else decides them."
        actions={data && data.overdue > 0 ? <Tag color="red">{data.overdue} overdue</Tag> : undefined} />
      <Card>
        <FitTable<ApprovalItem> rowKey={(r) => `${r.type}-${r.id}`} loading={isLoading} dataSource={data?.items ?? []} pagination={{ pageSize: 25, hideOnSinglePage: true }}
          locale={{ emptyText: "Nothing is waiting for you." }}
          columns={[
            { title: "What", key: "w", render: (_, r) => (<><strong>{r.title}</strong><br /><span className="text-gray-500">{r.detail}</span></>) },
            { title: "Type", dataIndex: "type", render: (v: string) => <Tag>{v === "Adjustment" ? "Memo" : "Discount"}</Tag> },
            { title: "Amount", dataIndex: "amount", align: "right", render: (v: number | null) => (v === null ? "—" : formatMoney(v, currency)) },
            { title: "Needs", dataIndex: "step" },
            { title: "Asked by", dataIndex: "requestedBy" },
            { title: "Waiting", key: "t", render: (_, r) => <Tag color={r.overdue ? "red" : "default"}>{waiting(r.waitingHours)}{r.overdue ? " · overdue" : ""}</Tag> },
            { title: "", key: "a", render: (_, r) => <Link to={r.path as "/adjustments"}>Open</Link> },
          ]} />
      </Card>
    </>
  );
}

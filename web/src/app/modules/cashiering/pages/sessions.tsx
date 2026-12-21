import { Card, Tag } from "antd";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { useSessions } from "../hooks/use-cashiering-queries";
import type { Session } from "../models/cashiering.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

export default function Sessions() {
  const currency = useCurrency();
  const { data, isLoading } = useSessions();
  const money = (v: number | null) => (v === null ? "—" : formatMoney(v, currency));
  return (
    <>
      <PageHeader title="Cash sessions" subtitle="Each cashier's drawer, from opening to closing: what it should hold against what was counted." />
      <Card>
        <FitTable<Session> rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 25, hideOnSinglePage: true }}
          locale={{ emptyText: "No sessions yet." }}
          columns={[
            { title: "Date", dataIndex: "businessDate", render: formatDate },
            { title: "Cashier", dataIndex: "cashierName" },
            { title: "Status", dataIndex: "status", render: (v: Session["status"]) => <Tag color={v === "Open" ? "blue" : "default"}>{v}</Tag> },
            { title: "Payments", dataIndex: "payments", align: "right" },
            { title: "Opening float", dataIndex: "openingFloat", align: "right", render: money },
            { title: "Expected cash", dataIndex: "expectedCash", align: "right", render: money },
            { title: "Counted", dataIndex: "countedCash", align: "right", render: money },
            { title: "Difference", dataIndex: "variance", align: "right", render: (v: number | null) => (v === null ? "—" : v === 0 ? "Balanced" : <Tag color={v < 0 ? "red" : "orange"}>{v < 0 ? "Short" : "Over"} {formatMoney(Math.abs(v), currency)}</Tag>) },
            { title: "Notes", dataIndex: "notes", render: (v: string | null) => v ?? "—" },
          ]} />
      </Card>
    </>
  );
}

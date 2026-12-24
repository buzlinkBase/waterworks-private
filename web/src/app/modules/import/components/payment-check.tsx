import { Table, Typography } from "antd";
import { formatDate, formatMoney } from "@/shared/utils/format";
import type { AppTotal, PaymentLine } from "../models/import.model";

/** The file's total per payment app, to compare with the app's own report. */
export function AppTotals({ apps, currency }: { apps: AppTotal[]; currency: string }) {
  return (
    <Table<AppTotal> className="mb-4 max-w-md" size="small" rowKey="name" pagination={false} dataSource={apps}
      columns={[
        { title: "Payment app", dataIndex: "name" },
        { title: "Payments", dataIndex: "count", align: "right" },
        { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
      ]} />
  );
}

/** Who each payment goes to, and their balance before and after it. */
export function PaymentLines({ payments, currency }: { payments: PaymentLine[]; currency: string }) {
  return (
    <Table<PaymentLine> className="mt-4" size="small" rowKey="row" dataSource={payments} scroll={{ x: "max-content" }}
      title={() => <Typography.Text strong>The payments that will post</Typography.Text>}
      pagination={{ pageSize: 10, hideOnSinglePage: true, showSizeChanger: false }}
      columns={[
        { title: "Line", dataIndex: "row", width: 70 },
        { title: "Date", dataIndex: "date", render: formatDate },
        { title: "Payment", key: "p", render: (_, p) => `${p.appName} ${p.reference}` },
        { title: "Consumer", key: "c", render: (_, p) => `${p.consumerName} · ${p.accountNo}` },
        { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
        { title: "Balance before", dataIndex: "balanceBefore", align: "right", render: (v: number) => formatMoney(v, currency) },
        { title: "Balance after", dataIndex: "balanceAfter", align: "right", render: (v: number) => formatMoney(v, currency) },
        { title: "Advance credit", dataIndex: "advance", align: "right", render: (v: number) => (v > 0 ? formatMoney(v, currency) : "—") },
      ]} />
  );
}

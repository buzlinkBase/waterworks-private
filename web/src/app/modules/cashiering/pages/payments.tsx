import { useState } from "react";
import { Card, DatePicker, Input, Select, Tag } from "antd";
import dayjs from "dayjs";
import { PrinterOutlined, RedoOutlined, RollbackOutlined } from "@ant-design/icons";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { ReverseModal } from "../components/reverse-modal";
import { UndoReversalModal } from "../components/undo-reversal-modal";
import { useChannels, usePayments } from "../hooks/use-cashiering-queries";
import { cashieringApi } from "../services/cashiering.api";
import type { Payment } from "../models/cashiering.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

export default function Payments() {
  const currency = useCurrency();
  const { data: channels } = useChannels();
  const [search, setSearch] = useState("");
  const [channelId, setChannelId] = useState<string | undefined>();
  const [state, setState] = useState<"Posted" | "Reversed" | undefined>();
  const [range, setRange] = useState<[dayjs.Dayjs | null, dayjs.Dayjs | null] | null>(null);
  const [page, setPage] = useState(1);
  const [reversing, setReversing] = useState<Payment | null>(null);
  const [restoring, setRestoring] = useState<Payment | null>(null);
  const { data, isLoading } = usePayments({
    search: search || undefined, channelId, state, page, pageSize: 25,
    from: range?.[0]?.format("YYYY-MM-DD"), to: range?.[1]?.format("YYYY-MM-DD"),
  });

  return (
    <>
      <PageHeader title="Payments" subtitle="Every payment, from the counter and from payment apps. A cashier sees their own; a manager sees everyone's."
        actions={<ImportButton kinds={["biller-payments"]} label="Upload app payments" />} />
      <Card>
        <div className="mb-4 flex flex-wrap gap-2">
          <Input.Search allowClear className="w-64" placeholder="Receipt, reference, name or account" onSearch={(v) => { setSearch(v); setPage(1); }} />
          <DatePicker.RangePicker onChange={(v) => { setRange(v); setPage(1); }} />
          <Select allowClear placeholder="Any channel" className="w-40" value={channelId} onChange={(v) => { setChannelId(v); setPage(1); }} options={(channels ?? []).map((c) => ({ value: c.id, label: c.name }))} />
          <Select allowClear placeholder="Any status" className="w-36" value={state} onChange={(v) => { setState(v); setPage(1); }} options={[{ value: "Posted", label: "Posted" }, { value: "Reversed", label: "Reversed" }]} />
        </div>
        <FitTable<Payment> rowKey="id" loading={isLoading} dataSource={data?.items ?? []}
          pagination={{ current: page, pageSize: 25, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false, hideOnSinglePage: true }}
          locale={{ emptyText: "No payments found." }}
          columns={[
            { title: "Receipt no.", dataIndex: "receiptNumber" },
            { title: "Date", dataIndex: "transactionDate", render: formatDate },
            { title: "Consumer", key: "c", render: (_, p) => `${p.consumerName} · ${p.accountNo}` },
            { title: "Channel", key: "ch", render: (_, p) => (p.reference ? `${p.channelName} ${p.reference}` : p.channelName) },
            { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
            { title: "Received by", dataIndex: "receivedBy" },
            { title: "Status", dataIndex: "status", render: (v: Payment["status"], p) => (v === "Posted" ? <Tag color="green">Posted</Tag> : <Tag color="red" title={p.reversalReason ?? undefined}>Reversed</Tag>) },
            {
              title: "", key: "a", render: (_, p) => (
                <RowActions>
                  <IconAction title="Receipt" icon={<PrinterOutlined />} onClick={() => void openFile(cashieringApi.receiptUrl(p.id))} />
                  {p.status === "Posted" && <PermissionGate permission="waterworks:Cashiering:Reverse"><IconAction title="Reverse the payment" icon={<RollbackOutlined />} danger write onClick={() => setReversing(p)} /></PermissionGate>}
                  {p.status === "Reversed" && <PermissionGate permission="waterworks:Cashiering:Reverse"><IconAction title="Undo the reversal" icon={<RedoOutlined />} write onClick={() => setRestoring(p)} /></PermissionGate>}
                </RowActions>
              ),
            },
          ]} />
      </Card>
      <ReverseModal payment={reversing} onClose={() => setReversing(null)} />
      <UndoReversalModal payment={restoring} onClose={() => setRestoring(null)} />
    </>
  );
}

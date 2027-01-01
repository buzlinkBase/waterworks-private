import { useMemo, useRef, useState } from "react";
import { Alert, Card, Descriptions, Empty, Form, Input, InputNumber, List, Radio, Space, Spin, Table, Tag, Typography, DatePicker } from "antd";
import dayjs from "dayjs";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { BillLink } from "@/app/modules/billing/components/bill-link";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { previewAllocation } from "../allocation";
import { CloseSessionModal } from "../components/close-session-modal";
import { useChannels, useDue, useLookup, useMySession, useOpenSession, useReceive } from "../hooks/use-cashiering-queries";
import { cashieringApi } from "../services/cashiering.api";
import type { Payment } from "../models/cashiering.model";

export default function Counter() {
  const { data: session, isLoading } = useMySession();
  if (isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  return (
    <>
      <PageHeader title="Cashier counter" subtitle="Receive a payment, give the official receipt, and close your drawer at the end of the day." />
      {session ? <Open /> : <OpenSessionCard />}
    </>
  );
}

function OpenSessionCard() {
  const open = useOpenSession();
  const [amount, setAmount] = useState<number | null>(0);
  return (
    <Card className="max-w-md" title="Open your session">
      <p className="mt-0 text-gray-500">Count the cash you start with in the drawer. Payments can be received only while your session is open.</p>
      <Form layout="vertical" onFinish={() => open.mutate(amount ?? 0)}>
        <Form.Item label="Opening float">
          <InputNumber autoFocus className="w-full" min={0} precision={2} value={amount} onChange={setAmount} />
        </Form.Item>
        <Button type="primary" htmlType="submit" loading={open.isPending}>Open session</Button>
      </Form>
    </Card>
  );
}

function Open() {
  const currency = useCurrency();
  const { data: session } = useMySession();
  const canClose = useHasPermission("waterworks:Cashiering:Close");
  const [closing, setClosing] = useState(false);
  const [search, setSearch] = useState("");
  const [consumerId, setConsumerId] = useState<string | null>(null);
  const [receipt, setReceipt] = useState<Payment | null>(null);
  const hits = useLookup(search);
  if (!session) return null;

  return (
    <div className="flex flex-col gap-4">
      <Card size="small">
        <div className="flex flex-wrap items-center justify-between gap-3">
          <Descriptions size="small" column={{ xs: 1, sm: 2, lg: 4 }} items={[
            { key: "f", label: "Opening float", children: formatMoney(session.openingFloat, currency) },
            { key: "p", label: "Payments", children: session.payments },
            { key: "c", label: "Cash received", children: formatMoney(session.cashCollected, currency) },
            { key: "e", label: "Should be in the drawer", children: <strong>{formatMoney(session.expectedCash, currency)}</strong> },
          ]} />
          {canClose && <Button onClick={() => setClosing(true)}>Close session</Button>}
        </div>
      </Card>
      <CloseSessionModal session={session} open={closing} onClose={() => setClosing(false)} />

      {receipt && (
        <Alert type="success" showIcon closable onClose={() => setReceipt(null)}
          message={`OR ${receipt.receiptNumber} · ${formatMoney(receipt.amount, currency)} from ${receipt.consumerName}`}
          description={receipt.advanceAmount > 0 ? `${formatMoney(receipt.advanceAmount, currency)} is kept as advance credit.` : undefined}
          action={<Button size="small" onClick={() => void openFile(cashieringApi.receiptUrl(receipt.id))}>Print receipt</Button>} />
      )}

      <div className="grid gap-4 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
        <Card title="Find the consumer">
          <Input.Search allowClear autoFocus placeholder="Name, account number or meter number" value={search}
            onChange={(e) => { setSearch(e.target.value); if (!e.target.value) setConsumerId(null); }} />
          <List className="mt-2" loading={hits.isFetching} dataSource={hits.data ?? []}
            locale={{ emptyText: search.trim().length < 2 ? "Type at least 2 characters." : "No consumer found." }}
            renderItem={(h) => (
              <List.Item className={`cursor-pointer ${h.id === consumerId ? "bg-blue-50" : ""}`} onClick={() => { setConsumerId(h.id); setReceipt(null); }}>
                <div>
                  <Typography.Text strong>{h.name}</Typography.Text> <Typography.Text type="secondary">{h.accountNo}</Typography.Text>
                  <br /><Typography.Text type="secondary">{h.address ?? "No address"}{h.meterNo ? ` · Meter ${h.meterNo}` : ""}</Typography.Text>
                </div>
                <Typography.Text type={h.balance > 0 ? "danger" : "secondary"}>{formatMoney(h.balance, currency)}</Typography.Text>
              </List.Item>
            )} />
        </Card>
        {consumerId
          ? <Payment key={consumerId} consumerId={consumerId} onPaid={(p) => { setReceipt(p); setConsumerId(null); setSearch(""); }} />
          : <Card><Empty description="Choose a consumer to take a payment." /></Card>}
      </div>
    </div>
  );
}

function Payment({ consumerId, onPaid }: { consumerId: string; onPaid: (p: Payment) => void }) {
  const currency = useCurrency();
  const { data: due, isLoading } = useDue(consumerId);
  const { data: all } = useChannels();
  const channels = all?.filter((c) => !c.isBiller);
  const receive = useReceive();
  const [amount, setAmount] = useState<number | null>(null);
  const [channelId, setChannelId] = useState<string | null>(null);
  const [reference, setReference] = useState("");
  const [payor, setPayor] = useState("");
  const [date, setDate] = useState<dayjs.Dayjs | null>(null);
  // One key per attempt: a retry after a lost answer returns the same receipt instead of taking the money twice.
  const key = useRef(crypto.randomUUID());

  const channel = channels?.find((c) => c.id === (channelId ?? channels[0]?.id));
  const preview = useMemo(() => previewAllocation(due?.openItems ?? [], amount ?? 0), [due, amount]);
  if (isLoading || !due) return <Card loading />;
  const needsReference = !!channel && !channel.isCash;
  const valid = !!channel && (amount ?? 0) > 0 && (!needsReference || reference.trim().length > 0);

  const submit = async () => {
    const paid = await receive.mutateAsync({
      consumerId, channelId: channel!.id, amount: amount!, transactionDate: date ? date.format("YYYY-MM-DD") : null,
      reference: reference.trim() || null, payorName: payor.trim() || null, idempotencyKey: key.current,
    });
    key.current = crypto.randomUUID();
    onPaid(paid);
  };

  return (
    <Card title={<Space><span>{due.name}</span><Typography.Text type="secondary">{due.accountNo}</Typography.Text>{due.state !== "Active" && <Tag>{due.state}</Tag>}</Space>}
      extra={<Typography.Text strong type={due.balance > 0 ? "danger" : undefined}>Balance {formatMoney(due.balance, currency)}</Typography.Text>}>
      {due.advanceCredit > 0 && <Alert className="mb-3" type="info" showIcon message={`Holds ${formatMoney(due.advanceCredit, currency)} in advance credit.`} />}
      <Table size="small" rowKey="ledgerEntryId" pagination={false} dataSource={due.openItems} locale={{ emptyText: "Nothing is due." }}
        columns={[
          { title: "Date", dataIndex: "date", render: formatDate },
          { title: "Item", dataIndex: "description", render: (v: string, r) => (r.billId ? <BillLink billId={r.billId}>{v}</BillLink> : v) },
          { title: "Open", dataIndex: "open", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "This payment", key: "pay", align: "right", render: (_, r) => { const s = preview.shares.find((x) => x.item.ledgerEntryId === r.ledgerEntryId); return s ? <Typography.Text type="success">{formatMoney(s.amount, currency)}</Typography.Text> : "—"; } },
        ]} />
      <Form layout="vertical" className="mt-4" onFinish={() => void submit()}>
        <Form.Item label="Amount received" extra={due.balance > 0 ? <a onClick={() => setAmount(due.balance)}>Pay the full balance ({formatMoney(due.balance, currency)})</a> : undefined}>
          <InputNumber autoFocus className="w-full" min={0} precision={2} value={amount} onChange={setAmount} />
        </Form.Item>
        {preview.advance > 0 && (amount ?? 0) > 0 && <Alert className="mb-3" type="warning" showIcon message={`${formatMoney(preview.advance, currency)} is more than is owed. It will be kept as advance credit.`} />}
        <Form.Item label="Paid by">
          <Radio.Group optionType="button" value={channel?.id} onChange={(e) => setChannelId(e.target.value)} options={(channels ?? []).map((c) => ({ value: c.id, label: c.name }))} />
        </Form.Item>
        {needsReference && <Form.Item label={`${channel!.name} number or reference`}><Input value={reference} onChange={(e) => setReference(e.target.value)} maxLength={100} /></Form.Item>}
        <div className="grid gap-3 sm:grid-cols-2">
          <Form.Item label="Payor, if not the consumer"><Input value={payor} onChange={(e) => setPayor(e.target.value)} maxLength={150} /></Form.Item>
          <Form.Item label="Date" extra="Today unless the location allows an earlier date.">
            <DatePicker className="w-full" value={date} onChange={setDate} disabledDate={(d) => d.isAfter(dayjs(), "day")} />
          </Form.Item>
        </div>
        <Button type="primary" htmlType="submit" disabled={!valid} loading={receive.isPending}>Receive payment</Button>
      </Form>
    </Card>
  );
}


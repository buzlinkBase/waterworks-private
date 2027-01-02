import { useEffect, useMemo, useRef, useState, type KeyboardEvent } from "react";
import { Alert, Card, Checkbox, Descriptions, Empty, Form, Input, InputNumber, List, Pagination, Radio, Space, Spin, Table, Tag, Typography, DatePicker, type InputRef } from "antd";
import dayjs from "dayjs";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { BillLink } from "@/app/modules/billing/components/bill-link";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { amountThrough, coverage, penaltyLeft, previewAllocation } from "../allocation";
import { CloseSessionModal } from "../components/close-session-modal";
import { useChannels, useDue, useLookup, useMySession, useOpenSession, useReceive } from "../hooks/use-cashiering-queries";
import { cashieringApi } from "../services/cashiering.api";
import type { Payment } from "../models/cashiering.model";

const AMOUNT_ID = "counter-amount";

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
  const [all, setAll] = useState(false);
  const [page, setPage] = useState(1);
  const hits = useLookup(search, all, page);
  const searchBox = useRef<InputRef>(null);
  // While typing, the query still holds the last search's consumers: show them, but never pick one of them with Enter.
  const searching = all || search.trim().length >= 2;
  const list = searching ? (hits.data?.items ?? []) : [];
  const ready = list.length > 0 && !hits.isPlaceholderData;
  const [active, setActive] = useState(0);
  const [enterWaiting, setEnterWaiting] = useState(false);

  const choose = (id: string) => {
    setReceipt(null);
    if (id === consumerId) document.getElementById(AMOUNT_ID)?.focus();
    else setConsumerId(id);
  };
  // Enter was pressed before the search answered: open the consumer if there is only one, otherwise leave the choice.
  useEffect(() => {
    if (!enterWaiting || hits.isPlaceholderData || !hits.data) return;
    setEnterWaiting(false);
    if (hits.data.total === 1) { setReceipt(null); setConsumerId(hits.data.items[0].id); }
  }, [enterWaiting, hits.data, hits.isPlaceholderData]);

  const pages = all && hits.data ? Math.ceil(hits.data.total / hits.data.pageSize) : 1;
  const goTo = (next: number) => { setPage(next); setActive(0); setEnterWaiting(false); searchBox.current?.focus(); };
  const toggleAll = () => { setAll(!all); goTo(1); };

  const onSearchKey = (e: KeyboardEvent) => {
    if (e.key === "Enter") {
      if (ready) choose(list[active].id);
      else if (search.trim().length >= 2) setEnterWaiting(true);
    } else if ((e.key === "PageDown" || e.key === "PageUp") && ready && pages > 1) {
      e.preventDefault();
      goTo(Math.min(Math.max(page + (e.key === "PageDown" ? 1 : -1), 1), pages));
    } else if ((e.key === "ArrowDown" || e.key === "ArrowUp") && ready) {
      e.preventDefault();
      const next = Math.min(Math.max(active + (e.key === "ArrowDown" ? 1 : -1), 0), list.length - 1);
      setActive(next);
      document.getElementById(`hit-${list[next].id}`)?.scrollIntoView?.({ block: "nearest" });
    }
  };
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
          description={[
            receipt.advanceAmount > 0 && `${formatMoney(receipt.advanceAmount, currency)} is kept as advance credit.`,
            receipt.earlyPaymentCredit > 0 && `Paid early: ${formatMoney(receipt.earlyPaymentCredit, currency)} discount is credited to the next bill.`,
          ].filter(Boolean).join(" ") || undefined}
          action={<Button size="small" onClick={() => void openFile(cashieringApi.receiptUrl(receipt.id))}>Print receipt</Button>} />
      )}

      <div className="grid gap-4 lg:grid-cols-[minmax(0,2fr)_minmax(0,3fr)]">
        <Card title="Find the consumer">
          <div className="flex gap-2">
            <Input.Search className="min-w-0 flex-1" ref={searchBox} allowClear autoFocus placeholder="Name, account number or meter number" value={search} onKeyDown={onSearchKey}
              aria-activedescendant={ready ? `hit-${list[active].id}` : undefined}
              onChange={(e) => { setSearch(e.target.value); setPage(1); setActive(0); setEnterWaiting(false); if (!e.target.value) setConsumerId(null); }} />
            <Button onClick={toggleAll}>{all ? "Hide all" : "Show all"}</Button>
          </div>
          {ready && <Typography.Text type="secondary" className="mt-2 block text-xs">↑ ↓ to choose, Enter to open{pages > 1 ? ", Page Up and Page Down for more" : ""}</Typography.Text>}
          <List className="mt-2" loading={hits.isFetching} dataSource={list}
            locale={{ emptyText: !searching ? "Type at least 2 characters, or press Show all." : "No consumer found." }}
            renderItem={(h, i) => (
              <List.Item id={`hit-${h.id}`} aria-current={h.id === consumerId} className={`cursor-pointer rounded-lg !px-3 ${h.id === consumerId ? "bg-(--bg-selected)" : ready && i === active ? "bg-(--ant-color-fill-tertiary)" : ""}`}
                onClick={() => { setActive(i); choose(h.id); }}>
                <div>
                  <Typography.Text strong>{h.name}</Typography.Text> <Typography.Text type="secondary">{h.accountNo}</Typography.Text>
                  <br /><Typography.Text type="secondary">{h.address ?? "No address"}{h.meterNo ? ` · Meter ${h.meterNo}` : ""}</Typography.Text>
                </div>
                <Typography.Text strong className="!text-xl whitespace-nowrap" type={h.balance > 0 ? "danger" : "secondary"}>{formatMoney(h.balance, currency)}</Typography.Text>
              </List.Item>
            )} />
          {pages > 1 && <Pagination className="mt-3" size="small" align="center" showSizeChanger={false} current={page} pageSize={hits.data!.pageSize} total={hits.data!.total} onChange={goTo} />}
        </Card>
        {consumerId
          ? <Payment key={consumerId} consumerId={consumerId} onBack={() => searchBox.current?.focus()}
              onPaid={(p) => { setReceipt(p); setConsumerId(null); setSearch(""); setPage(1); setActive(0); searchBox.current?.focus(); }} />
          : <Card><Empty description="Choose a consumer to take a payment." /></Card>}
      </div>
    </div>
  );
}

function Payment({ consumerId, onPaid, onBack }: { consumerId: string; onPaid: (p: Payment) => void; onBack: () => void }) {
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
  // The ticks are read from the amount, so the two never disagree. Ticking an item pays it and every older one.
  const items = due.openItems;
  const covered = coverage(items, amount ?? 0);
  const allPaid = covered.every((c) => c === "full");
  const left = penaltyLeft(items, amount ?? 0);
  const payThrough = (count: number) => setAmount(amountThrough(items, count) || null);
  const needsReference = !!channel && !channel.isCash;
  const valid = !!channel && (amount ?? 0) > 0 && (!needsReference || reference.trim().length > 0);

  const submit = async () => {
    if (!valid || receive.isPending) return;
    const paid = await receive.mutateAsync({
      consumerId, channelId: channel!.id, amount: amount!, transactionDate: date ? date.format("YYYY-MM-DD") : null,
      reference: reference.trim() || null, payorName: payor.trim() || null, idempotencyKey: key.current,
    });
    key.current = crypto.randomUUID();
    onPaid(paid);
  };

  return (
    <Card title={<Space><span>{due.name}</span><Typography.Text type="secondary">{due.accountNo}</Typography.Text>{due.state !== "Active" && <Tag>{due.state}</Tag>}</Space>}
      extra={<Typography.Text strong className="!text-2xl" type={due.balance > 0 ? "danger" : undefined}>Balance {formatMoney(due.balance, currency)}</Typography.Text>}>
      {due.advanceCredit > 0 && <Alert className="mb-3" type="info" showIcon message={`Holds ${formatMoney(due.advanceCredit, currency)} in advance credit.`} />}
      <Table size="small" rowKey="ledgerEntryId" pagination={false} dataSource={items} locale={{ emptyText: "Nothing is due." }}
        columns={[
          {
            key: "tick", width: 40,
            title: items.length > 0 && <Checkbox aria-label="Pay all" checked={allPaid} indeterminate={!allPaid && covered[0] !== "none"} onChange={(e) => payThrough(e.target.checked ? items.length : 0)} />,
            render: (_, r, i) => <Checkbox aria-label={`Pay ${r.description}`} checked={covered[i] === "full"} indeterminate={covered[i] === "part"} onChange={(e) => payThrough(e.target.checked ? i + 1 : i)} />,
          },
          { title: "Date", dataIndex: "date", render: formatDate },
          { title: "Bill no.", key: "bill", render: (_, r) => (r.billId ? <BillLink billId={r.billId}>{r.reference}</BillLink> : "—") },
          { title: "Item", dataIndex: "description", render: (v: string, r) => (r.billId ? <BillLink billId={r.billId}>{v}</BillLink> : v) },
          { title: "Open", dataIndex: "open", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "This payment", key: "pay", align: "right", render: (_, r) => { const s = preview.shares.find((x) => x.item.ledgerEntryId === r.ledgerEntryId); return s ? <Typography.Text type="success">{formatMoney(s.amount, currency)}</Typography.Text> : "—"; } },
        ]} />
      {items.length > 1 && <Typography.Text type="secondary" className="mt-2 block">Tick the bills to pay. Older ones are always paid first.</Typography.Text>}
      <Form layout="vertical" className="mt-4" onFinish={() => void submit()}>
        <Form.Item label="Amount received" extra={due.balance > 0 ? <Button type="link" size="small" htmlType="button" className="h-auto !px-0" onClick={() => setAmount(due.balance)}>Pay the full balance ({formatMoney(due.balance, currency)})</Button> : undefined}>
          <InputNumber id={AMOUNT_ID} autoFocus className="w-full" min={0} precision={2} value={amount} onChange={setAmount} onKeyDown={(e) => { if (e.key === "Escape") onBack(); }} />
        </Form.Item>
        {preview.advance > 0 && (amount ?? 0) > 0 && <Alert className="mb-3" type="warning" showIcon message={`${formatMoney(preview.advance, currency)} is more than is owed. It will be kept as advance credit.`} />}
        {left && (
          <Alert className="mb-3" type="info" showIcon message={`${formatMoney(left.amount, currency)} in penalties is left unpaid.`}
            description={`It stays on the balance and is paid first next time.${left.earlyDiscount > 0 && left.earlyUntil ? ` If it is also paid by ${formatDate(left.earlyUntil)}, the ${formatMoney(left.earlyDiscount, currency)} early payment discount is earned.` : ""}`} />
        )}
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


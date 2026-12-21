import { useState } from "react";
import { Alert, Card, Input, InputNumber, Select, Tabs, Tag, Typography } from "antd";
import { Link } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { OrderActions } from "../components/order-actions";
import { useCandidates, useCreateOrders, useOrders, useRules, useSaveRules } from "../hooks/use-disconnection-queries";
import type { Candidate, Order, OrderStatus, Rules } from "../models/disconnection.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const STATUS_COLOR: Record<OrderStatus, string> = {
  Pending: "gold", Approved: "cyan", Disconnected: "red", Reconnecting: "orange", Reconnected: "green", Rejected: "default", Cancelled: "default",
};

export default function Disconnections() {
  const canList = useHasPermission("waterworks:Disconnection:Request");
  const canSeeRules = useHasPermission("waterworks:Location Settings:View");
  return (
    <>
      <PageHeader title="Disconnection" subtitle="Who is past a disconnection date with a bill unpaid, the work orders to cut the service, and reconnection once everything owed is paid." />
      <Tabs items={[
        ...(canList ? [{ key: "list", label: "Overdue list", children: <List /> }] : []),
        { key: "orders", label: "Work orders", children: <Orders /> },
        ...(canSeeRules ? [{ key: "rules", label: "Rules", children: <RulesCard /> }] : []),
      ]} />
    </>
  );
}

function List() {
  const currency = useCurrency();
  const { data, isLoading } = useCandidates(true);
  const create = useCreateOrders();
  const [selected, setSelected] = useState<string[]>([]);
  const [notes, setNotes] = useState("");
  return (
    <Card>
      <Alert className="mb-4" type="info" showIcon message="Choose who to put forward. A different person approves the work order; nobody is cut until the crew marks it done." />
      <div className="mb-4 flex flex-wrap items-center gap-2">
        <Input className="w-72" placeholder="Note for the work orders (optional)" maxLength={500} value={notes} onChange={(e) => setNotes(e.target.value)} />
        <Button type="primary" disabled={selected.length === 0} loading={create.isPending}
          onClick={async () => { await create.mutateAsync({ ids: selected, notes: notes.trim() || null }); setSelected([]); setNotes(""); }}>
          Make work orders{selected.length ? ` (${selected.length})` : ""}
        </Button>
        <Typography.Text type="secondary">{data ? `${data.length} overdue` : ""}</Typography.Text>
      </div>
      <FitTable<Candidate> rowKey="consumerId" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 50, hideOnSinglePage: true }}
        locale={{ emptyText: "Nobody is past a disconnection date with a bill unpaid." }}
        rowSelection={{ selectedRowKeys: selected, onChange: (keys) => setSelected(keys as string[]) }}
        columns={[
          { title: "Consumer", key: "c", render: (_, r) => (<Link to="/consumers/$id" params={{ id: r.consumerId }}>{r.name} · {r.accountNo}</Link>) },
          { title: "Route", dataIndex: "routeName" },
          { title: "Overdue bills", dataIndex: "overdueBills", align: "right" },
          { title: "Overdue", dataIndex: "amountDue", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Total balance", dataIndex: "balance", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Since", dataIndex: "oldestDisconnectionDate", render: (v: string, r) => <>{formatDate(v)} <Tag color={r.daysPast > 30 ? "red" : "orange"}>{r.daysPast} days</Tag></> },
        ]} />
    </Card>
  );
}

function Orders() {
  const currency = useCurrency();
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<string | undefined>("Open");
  const [page, setPage] = useState(1);
  const { data, isLoading } = useOrders({ search: search || undefined, status, page, pageSize: 25 });
  return (
    <Card>
      <div className="mb-4 flex flex-wrap gap-2">
        <Input.Search allowClear className="w-64" placeholder="Name, account or order number" onSearch={(v) => { setSearch(v); setPage(1); }} />
        <Select allowClear placeholder="Any status" className="w-44" value={status} onChange={(v) => { setStatus(v); setPage(1); }}
          options={[{ value: "Open", label: "In progress" }, ...(["Pending", "Approved", "Disconnected", "Reconnecting", "Reconnected", "Rejected", "Cancelled"] as const).map((s) => ({ value: s, label: s }))]} />
      </div>
      <FitTable<Order> rowKey="id" loading={isLoading} dataSource={data?.items ?? []}
        pagination={{ current: page, pageSize: 25, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false, hideOnSinglePage: true }}
        locale={{ emptyText: "No work orders found." }}
        columns={[
          { title: "Order", dataIndex: "orderNumber" },
          { title: "Consumer", key: "c", render: (_, o) => (<Link to="/consumers/$id" params={{ id: o.consumerId }}>{o.consumerName} · {o.accountNo}</Link>) },
          { title: "Status", dataIndex: "status", render: (v: OrderStatus, o) => <Tag color={STATUS_COLOR[v]} title={o.decisionReason ?? undefined}>{v}</Tag> },
          { title: "Was overdue", dataIndex: "amountDue", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Owes now", dataIndex: "balance", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Cut on", dataIndex: "disconnectedOn", render: (v: string | null) => formatDate(v) },
          { title: "Reconnection fee", dataIndex: "reconnectionFee", align: "right", render: (v: number) => (v > 0 ? formatMoney(v, currency) : "—") },
          { title: "Listed by", dataIndex: "requestedBy" },
          { title: "", key: "a", render: (_, o) => <OrderActions order={o} /> },
        ]} />
    </Card>
  );
}

function RulesCard() {
  const currency = useCurrency();
  const { data } = useRules();
  const save = useSaveRules();
  const [draft, setDraft] = useState<Rules | null>(null);
  const rules = draft ?? data;
  if (!rules) return <Card loading />;
  return (
    <Card className="max-w-xl">
      <div className="grid gap-3 sm:grid-cols-2">
        <label>List a consumer only when the overdue amount is at least
          <InputNumber className="mt-1 w-full" min={0} precision={2} value={rules.minAmount} onChange={(v) => setDraft({ ...rules, minAmount: v ?? 0 })} />
        </label>
        <label>Reconnection fee
          <InputNumber className="mt-1 w-full" min={0} precision={2} value={rules.reconnectionFee} onChange={(v) => setDraft({ ...rules, reconnectionFee: v ?? 0 })} />
        </label>
        <label>Notice period (days after the disconnection date)
          <InputNumber className="mt-1 w-full" min={0} max={60} precision={0} value={rules.noticeDays} onChange={(v) => setDraft({ ...rules, noticeDays: v ?? 0 })} />
        </label>
        <label>No-disconnect days
          <Input className="mt-1" placeholder="Sat, Sun, 2026-12-25" value={rules.noDisconnectDays ?? ""} onChange={(e) => setDraft({ ...rules, noDisconnectDays: e.target.value || null })} />
        </label>
      </div>
      <Typography.Paragraph type="secondary" className="mt-3">
        A consumer is overdue when a posted bill is past its disconnection date (set per zone in the billing period) and still unpaid. {rules.reconnectionFee > 0 ? `Reconnecting costs ${formatMoney(rules.reconnectionFee, currency)}, charged when it is requested.` : "There is no reconnection fee."}
      </Typography.Paragraph>
      <PermissionGate permission="waterworks:Location Settings:Edit">
        <Button type="primary" disabled={!draft} loading={save.isPending} onClick={async () => { await save.mutateAsync(rules); setDraft(null); }}>Save</Button>
      </PermissionGate>
    </Card>
  );
}

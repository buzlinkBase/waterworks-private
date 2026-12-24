import { useState } from "react";
import { Alert, Card, Input, Select, Tabs, Tag, Typography } from "antd";
import { Link } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { SettingsLink } from "@/app/modules/settings/components/settings-link";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { PrinterOutlined } from "@ant-design/icons";
import { openFile } from "@/shared/utils/open-file";
import { NoticesTab } from "../components/notices-tab";
import { OrderActions } from "../components/order-actions";
import { OrderDrawer } from "../components/order-drawer";
import { disconnectionApi } from "../services/disconnection.api";
import { useCandidates, useCreateOrders, useOrders } from "../hooks/use-disconnection-queries";
import type { Candidate, Order, OrderStatus } from "../models/disconnection.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const STATUS_COLOR: Record<OrderStatus, string> = {
  Pending: "gold", Approved: "cyan", Disconnected: "red", Reconnecting: "orange", Reconnected: "green", Rejected: "default", Cancelled: "default",
};

export default function Disconnections() {
  const canList = useHasPermission("waterworks:Disconnection:Request");
  return (
    <>
      <PageHeader title="Disconnection" actions={<SettingsLink section="disconnection" />}
        subtitle="Give notice, make the work order, have it approved, cut the service, and reconnect once everything owed is paid. To disconnect for another reason, open the consumer's page." />
      <Tabs items={[
        ...(canList ? [{ key: "notices", label: "Notices", children: <NoticesTab /> }, { key: "list", label: "Overdue list", children: <List /> }] : []),
        { key: "orders", label: "Work orders", children: <Orders /> },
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
      <Alert className="mb-4" type="info" showIcon message="Choose who to put forward. The work order is approved first; nobody is cut until the crew marks it done." />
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
  const [openId, setOpenId] = useState<string | null>(null);
  const { data, isLoading } = useOrders({ search: search || undefined, status, page, pageSize: 25 });
  return (
    <Card>
      <div className="mb-4 flex flex-wrap gap-2">
        <Input.Search allowClear className="w-64" placeholder="Name, account or order number" onSearch={(v) => { setSearch(v); setPage(1); }} />
        <Select allowClear placeholder="Any status" className="w-44" value={status} onChange={(v) => { setStatus(v); setPage(1); }}
          options={[{ value: "Open", label: "In progress" }, ...(["Pending", "Approved", "Disconnected", "Reconnecting", "Reconnected", "Rejected", "Cancelled"] as const).map((s) => ({ value: s, label: s }))]} />
        <Button icon={<PrinterOutlined />} onClick={() => void openFile(disconnectionApi.crewSheetPdf)}>Print crew sheet</Button>
      </div>
      <FitTable<Order> rowKey="id" loading={isLoading} dataSource={data?.items ?? []}
        pagination={{ current: page, pageSize: 25, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false, hideOnSinglePage: true }}
        locale={{ emptyText: "No work orders found." }}
        columns={[
          { title: "Order", dataIndex: "orderNumber", render: (v: string, o) => <Typography.Link onClick={() => setOpenId(o.id)}>{v}</Typography.Link> },
          { title: "Consumer", key: "c", render: (_, o) => (<Link to="/consumers/$id" params={{ id: o.consumerId }}>{o.consumerName} · {o.accountNo}</Link>) },
          { title: "Status", dataIndex: "status", render: (v: OrderStatus, o) => <Tag color={STATUS_COLOR[v]} title={o.decisionReason ?? undefined}>{v}</Tag> },
          { title: "Reason", dataIndex: "reason", render: (v: string, o) => <>{v}{o.overdueNow === 0 && <Tag className="ml-2" color="green">Paid</Tag>}</> },
          { title: "Was overdue", dataIndex: "amountDue", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Owes now", dataIndex: "balance", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Cut on", dataIndex: "disconnectedOn", render: (v: string | null) => formatDate(v) },
          { title: "Reconnection fee", dataIndex: "reconnectionFee", align: "right", render: (v: number) => (v > 0 ? formatMoney(v, currency) : "—") },
          { title: "Listed by", dataIndex: "requestedBy" },
          { title: "", key: "a", render: (_, o) => <OrderActions order={o} /> },
        ]} />
      <OrderDrawer order={data?.items.find((o) => o.id === openId) ?? null} onClose={() => setOpenId(null)} />
    </Card>
  );
}

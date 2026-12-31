import { useState } from "react";
import { Card, Input, Select, Tag, Typography } from "antd";
import { Link, useNavigate } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { SettingsLink } from "@/app/modules/settings/components/settings-link";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { FileAddOutlined, FileTextOutlined, PrinterOutlined, UnorderedListOutlined } from "@ant-design/icons";
import { openFile } from "@/shared/utils/open-file";
import { DisconnectionApplicationModal } from "../components/disconnection-application-modal";
import { OrderActions } from "../components/order-actions";
import { OrderDrawer } from "../components/order-drawer";
import { disconnectionApi } from "../services/disconnection.api";
import { useOrders } from "../hooks/use-disconnection-queries";
import type { Order, OrderStatus } from "../models/disconnection.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const STATUS_COLOR: Record<OrderStatus, string> = {
  Pending: "gold", Approved: "cyan", Disconnected: "red", Reconnecting: "orange", Reconnected: "green", Rejected: "default", Cancelled: "default",
};

export default function Disconnections() {
  const navigate = useNavigate();
  const [applying, setApplying] = useState(false);
  return (
    <>
      <PageHeader title="Disconnection orders"
        actions={
          <>
            <PermissionGate permission="waterworks:Disconnection:Request"><Button icon={<UnorderedListOutlined />} onClick={() => void navigate({ to: "/disconnections/due" })}>For disconnection</Button></PermissionGate>
            <SettingsLink section="disconnection" />
            <PermissionGate permission="waterworks:Disconnection:Request"><Button type="primary" icon={<FileAddOutlined />} onClick={() => setApplying(true)}>New application</Button></PermissionGate>
          </>
        }
        subtitle="Have the order approved, cut the service, and reconnect once everything owed is paid. When a consumer asks to be disconnected, take a new application." />
      <Orders />
      <DisconnectionApplicationModal open={applying} onClose={() => setApplying(false)} />
    </>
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
        <Button icon={<FileTextOutlined />} onClick={() => void openFile(disconnectionApi.blankApplicationPdf)}>Print blank application</Button>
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

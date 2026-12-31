import { useMemo, useState } from "react";
import { Card, Input, Select, Tabs, Tag, Typography } from "antd";
import { CalendarOutlined, DownloadOutlined } from "@ant-design/icons";
import { Link } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { SettingsLink } from "@/app/modules/settings/components/settings-link";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { PromiseModal } from "../components/promise-modal";
import { PromisesTab } from "../components/promises-tab";
import { NoticesTab } from "../components/notices-tab";
import { useCandidates, useCreateOrders } from "../hooks/use-disconnection-queries";
import type { Candidate } from "../models/disconnection.model";
import { disconnectionApi } from "../services/disconnection.api";

/** Who is subject to disconnection for unpaid bills. Their work orders are on a page of their own. */
export default function ForDisconnection() {
  return (
    <>
      <PageHeader title="For disconnection" subtitle="Consumers with bills unpaid past their disconnection date. Making a work order moves them to Disconnection orders, where it is approved first."
        actions={<SettingsLink section="disconnection" />} />
      <Tabs items={[
        { key: "now", label: "Can be cut now", children: <DueList /> },
        { key: "notices", label: "Notices", children: <NoticesTab /> },
        { key: "promises", label: "Promised to pay", children: <PromisesTab /> },
      ]} />
    </>
  );
}

function DueList() {
  const currency = useCurrency();
  const { data, isLoading } = useCandidates(true);
  const create = useCreateOrders();
  const [search, setSearch] = useState("");
  const [route, setRoute] = useState<string | undefined>();
  const [selected, setSelected] = useState<string[]>([]);
  const [notes, setNotes] = useState("");
  const [promising, setPromising] = useState<Candidate | null>(null);

  const routes = useMemo(() => [...new Set((data ?? []).map((c) => c.routeName))].sort(), [data]);
  const rows = useMemo(() => {
    const text = search.trim().toLowerCase();
    return (data ?? []).filter((c) => (!route || c.routeName === route) && (!text || `${c.name} ${c.accountNo} ${c.address ?? ""}`.toLowerCase().includes(text)));
  }, [data, search, route]);
  // Only what is on screen is ordered: someone chosen, then filtered away, is left out.
  const chosen = selected.filter((id) => rows.some((r) => r.consumerId === id));

  return (
    <Card>
      <div className="mb-3 flex flex-wrap items-center gap-2">
        <Input allowClear className="w-64!" placeholder="Name, account or address" value={search} onChange={(e) => setSearch(e.target.value)} />
        <Select allowClear showSearch className="w-48" placeholder="Every route" value={route} onChange={setRoute} options={routes.map((r) => ({ value: r, label: r }))} />
        <Button icon={<DownloadOutlined />} disabled={!data?.length} onClick={() => void openFile(disconnectionApi.candidatesXlsx, { download: "for-disconnection.xlsx" })}>Export</Button>
        <Typography.Text type="secondary">{data ? `${rows.length} consumer(s) · ${formatMoney(rows.reduce((sum, c) => sum + c.amountDue, 0), currency)} overdue` : ""}</Typography.Text>
      </div>
      <div className="mb-4 flex flex-wrap items-center gap-2">
        <Input className="w-72!" placeholder="Note for the work orders (optional)" maxLength={500} value={notes} onChange={(e) => setNotes(e.target.value)} />
        <Button type="primary" disabled={chosen.length === 0} loading={create.isPending}
          onClick={async () => { await create.mutateAsync({ ids: chosen, notes: notes.trim() || null }); setSelected([]); setNotes(""); }}>
          Make work orders{chosen.length ? ` (${chosen.length})` : ""}
        </Button>
      </div>
      <FitTable<Candidate> rowKey="consumerId" loading={isLoading} dataSource={rows} pagination={{ pageSize: 50, hideOnSinglePage: true }}
        locale={{ emptyText: data?.length ? "Nobody matches." : "Nobody is past a disconnection date with a bill unpaid." }}
        rowSelection={{ selectedRowKeys: chosen, onChange: (keys) => setSelected(keys as string[]) }}
        columns={[
          { title: "Consumer", key: "c", render: (_, r) => (<><Link to="/consumers/$id" params={{ id: r.consumerId }}>{r.name} · {r.accountNo}</Link><br /><span className="text-gray-500">{r.address ?? "No address"}</span></>) },
          { title: "Route", dataIndex: "routeName" },
          { title: "Overdue bills", dataIndex: "overdueBills", align: "right" },
          { title: "Overdue", dataIndex: "amountDue", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Total balance", dataIndex: "balance", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Since", dataIndex: "oldestDisconnectionDate", render: (v: string, r) => <>{formatDate(v)} <Tag color={r.daysPast > 30 ? "red" : "orange"}>{r.daysPast} days</Tag>{r.brokenPromise && <><br /><Tag color="red">Promised {formatDate(r.brokenPromise)}, not kept</Tag></>}</> },
          { title: "", key: "a", render: (_, r) => <IconAction title="Promise to pay" icon={<CalendarOutlined />} write onClick={() => setPromising(r)} /> },
        ]} />
      <PromiseModal consumer={promising && { id: promising.consumerId, name: promising.name, owed: promising.amountDue }} onClose={() => setPromising(null)} />
    </Card>
  );
}

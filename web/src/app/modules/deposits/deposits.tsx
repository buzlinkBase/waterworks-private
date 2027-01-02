import { useMemo, useState } from "react";
import { Card, Input, Modal, Select, Statistic, Tabs, Tag, notification } from "antd";
import { DeleteOutlined, DownloadOutlined } from "@ant-design/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import httpClient from "@onepunch/core/http/http-client";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "deposits");

type DepositStatus = "NotPaid" | "Held" | "Waived" | "Returned";
interface Deposit {
  id: string; consumerId: string; accountNo: string; consumerName: string; routeName: string; applicationNumber: string | null; receiptNo: string | null; description: string;
  chargedOn: string | null; amount: number; waived: number; held: number; applied: number; refunded: number; returnedOn: string | null; status: DepositStatus;
}
interface Advance { consumerId: string; accountNo: string; consumerName: string; routeName: string; held: number; lastPaidOn: string | null; lastReceiptNo: string | null }
interface Report { totalHeld: number; totalNotPaid: number; rows: Deposit[]; totalAdvance: number; advances: Advance[] }

const STATUS: Record<DepositStatus, { label: string; color: string }> = {
  Held: { label: "Held", color: "green" }, NotPaid: { label: "Not paid", color: "red" }, Returned: { label: "Returned", color: "default" }, Waived: { label: "Waived", color: "purple" },
};

/** Whose deposit is held, how much in all, and what happened to the ones no longer held. What is paid in advance is on a tab of its own: bills use it, a deposit waits for the closing. */
export default function DepositsPage() {
  const currency = useCurrency();
  // Always read again on opening: payments and closed accounts change it from other pages.
  const { data, isLoading } = useQuery({ queryKey: ["waterworks", "deposits"], queryFn: () => httpClient.getUnwrapped<Report>(ENDPOINT), staleTime: 0 });
  const queryClient = useQueryClient();
  const remove = useMutation({
    mutationFn: (id: string) => httpClient.delete(`${ENDPOINT}/${id}`),
    onSuccess: () => { notification.success({ message: "Deposit removed." }); return queryClient.invalidateQueries({ queryKey: ["waterworks"] }); },
  });
  const askRemove = (r: Deposit) => Modal.confirm({
    title: "Remove this deposit?", okText: "Remove", okButtonProps: { danger: true }, onOk: () => remove.mutateAsync(r.id),
    content: `Do this only if it was loaded by mistake. ${r.consumerName} will no longer have ${formatMoney(r.amount, currency)} held.`,
  });
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<DepositStatus | undefined>();
  const rows = useMemo(() => {
    const text = search.trim().toLowerCase();
    return (data?.rows ?? []).filter((r) => (!status || r.status === status) && (!text || `${r.consumerName} ${r.accountNo} ${r.applicationNumber ?? ""} ${r.receiptNo ?? ""}`.toLowerCase().includes(text)));
  }, [data, search, status]);
  const advances = useMemo(() => {
    const text = search.trim().toLowerCase();
    return (data?.advances ?? []).filter((a) => !text || `${a.consumerName} ${a.accountNo} ${a.lastReceiptNo ?? ""}`.toLowerCase().includes(text));
  }, [data, search]);
  const [tab, setTab] = useState("deposits");
  const onAdvances = tab === "advances";
  const [file, name] = onAdvances ? ["advances/export", "advance-payments.xlsx"] : ["export", "deposits.xlsx"];
  const money = (v: number) => (v === 0 ? "—" : formatMoney(v, currency));

  return (
    <>
      <PageHeader title="Deposits" subtitle="Money held for consumers, not income. A deposit waits until the account is closed. An advance payment is used by the next bills."
        actions={<><ImportButton kinds={["consumer-deposits"]} /><PermissionGate permission="waterworks:Ledger:Export"><Button icon={<DownloadOutlined />} disabled={!(onAdvances ? data?.advances : data?.rows)?.length} onClick={() => void openFile(`${ENDPOINT}/${file}`, { download: name })}>Export</Button></PermissionGate></>} />
      <Card>
        <div className="mb-4 flex flex-wrap gap-10">
          <Statistic title="Deposits held now" value={data ? formatMoney(data.totalHeld, currency) : "…"} />
          <Statistic title="Deposits charged but not paid" value={data ? formatMoney(data.totalNotPaid, currency) : "…"} />
          <Statistic title="Held in advance" value={data ? formatMoney(data.totalAdvance, currency) : "…"} />
        </div>
        {/* Counted after the search, so a name typed on one tab shows where it was found. */}
        <Tabs activeKey={tab} onChange={setTab} items={[{ key: "deposits", label: `Deposits (${rows.length})` }, { key: "advances", label: `Advance payments (${advances.length})` }]} />
        <div className="mb-4 flex flex-wrap gap-2">
          <Input allowClear className="w-80!" placeholder={onAdvances ? "Name, account or receipt" : "Name, account, application or receipt"} value={search} onChange={(e) => setSearch(e.target.value)} />
          {!onAdvances && <Select allowClear className="w-44" placeholder="Any status" value={status} onChange={setStatus} options={(Object.keys(STATUS) as DepositStatus[]).map((s) => ({ value: s, label: STATUS[s].label }))} />}
        </div>
        {onAdvances ? (
          <FitTable<Advance> key="advances" rowKey="consumerId" loading={isLoading} dataSource={advances} pagination={{ pageSize: 50, hideOnSinglePage: true }}
            locale={{ emptyText: data?.advances.length ? "Nothing matches." : "Nobody has money in advance now. What a consumer pays beyond what they owe appears here until their bills use it." }}
            columns={[
              { title: "Consumer", key: "c", render: (_, a) => <Link to="/consumers/$id" params={{ id: a.consumerId }}>{a.consumerName} · {a.accountNo}</Link> },
              { title: "Route", dataIndex: "routeName" },
              { title: "Last advance payment", key: "p", render: (_, a) => (a.lastPaidOn ? `${formatDate(a.lastPaidOn)} · Receipt ${a.lastReceiptNo}` : "—") },
              { title: "Held in advance", dataIndex: "held", align: "right", render: money },
            ]} />
        ) : <FitTable<Deposit> key="deposits" rowKey="id" loading={isLoading} dataSource={rows} pagination={{ pageSize: 50, hideOnSinglePage: true }}
          locale={{ emptyText: data?.rows.length ? "Nothing matches." : "No deposits yet. A deposit appears here once a new connection that is charged one is approved. Import the ones you held before." }}
          columns={[
            { title: "Consumer", key: "c", render: (_, r) => <Link to="/consumers/$id" params={{ id: r.consumerId }}>{r.consumerName} · {r.accountNo}</Link> },
            { title: "Deposit", key: "d", render: (_, r) => <>{r.description}<br /><span className="text-gray-500">{[r.applicationNumber ?? "Before Water Works", r.receiptNo && `Receipt ${r.receiptNo}`, r.chargedOn && formatDate(r.chargedOn)].filter(Boolean).join(" · ")}</span></> },
            { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
            { title: "Held now", dataIndex: "held", align: "right", render: money },
            { title: "Used for bills", dataIndex: "applied", align: "right", render: money },
            { title: "Given back", dataIndex: "refunded", align: "right", render: money },
            {
              title: "Status", dataIndex: "status", render: (v: DepositStatus, r) => (
                <>
                  <Tag color={STATUS[v].color}>{STATUS[v].label}</Tag>{r.returnedOn && formatDate(r.returnedOn)}
                  {!r.applicationNumber && v === "Held" && (
                    <PermissionGate permission="waterworks:Data Import:Run"><IconAction title="Remove" icon={<DeleteOutlined />} danger onClick={() => askRemove(r)} /></PermissionGate>
                  )}
                </>
              ),
            },
          ]} />}
      </Card>
    </>
  );
}

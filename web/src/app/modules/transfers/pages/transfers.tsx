import { useState } from "react";
import { Alert, Card, Input, Select, Steps, Table, Tag } from "antd";
import { SettingOutlined } from "@ant-design/icons";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney, formatReading } from "@/shared/utils/format";
import { RequestTransferModal } from "../components/request-transfer-modal";
import { TransferActions } from "../components/transfer-actions";
import { KIND_LABEL, STATUS_COLOR, STATUS_LABEL } from "../constants/label.const";
import { useTransfers } from "../hooks/use-transfer-queries";
import type { Transfer, TransferCharge, TransferStatus } from "../models/transfer.model";

/** Where a transfer is on the way to the new place. */
const STEP: Partial<Record<TransferStatus, number>> = { ForInspection: 0, ForApproval: 1, Approved: 2, Completed: 4 };

export default function Transfers() {
  const navigate = useNavigate();
  // "Move the connection" on a consumer's page: the request opens with that consumer chosen.
  const { consumer } = useSearch({ strict: false }) as { consumer?: string };
  const [asking, setAsking] = useState(!!consumer);
  const close = () => {
    setAsking(false);
    // The next request, or a reload, starts blank.
    if (consumer) void navigate({ to: "/transfers", search: {}, replace: true } as never);
  };
  return (
    <>
      <PageHeader title="Transfers" subtitle="Move a connection to another place. The account keeps its number, bills, balance and deposit."
        actions={
          <>
            <PermissionGate permission="waterworks:Location Settings:View"><Button icon={<SettingOutlined />} onClick={() => void navigate({ to: "/settings/$section", params: { section: "transfers" } })}>Transfer rules</Button></PermissionGate>
            <PermissionGate permission="waterworks:Service Application:Create"><Button type="primary" onClick={() => setAsking(true)}>Move a connection</Button></PermissionGate>
          </>
        } />
      <List />
      <RequestTransferModal open={asking} startWith={consumer} onClose={close} />
    </>
  );
}

function List() {
  const currency = useCurrency();
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<string | undefined>("Open");
  const [page, setPage] = useState(1);
  const { data, isLoading } = useTransfers({ search: search || undefined, status, page, pageSize: 25 });
  return (
    <Card>
      <div className="mb-4 flex flex-wrap gap-2">
        <Input.Search allowClear className="w-64" placeholder="Name, account, transfer number or address" onSearch={(v) => { setSearch(v); setPage(1); }} />
        <Select allowClear placeholder="Any status" className="w-44" value={status} onChange={(v) => { setStatus(v); setPage(1); }}
          options={[{ value: "Open", label: "In progress" }, ...(Object.keys(STATUS_LABEL) as TransferStatus[]).map((s) => ({ value: s, label: STATUS_LABEL[s] }))]} />
      </div>
      <FitTable<Transfer> rowKey="id" loading={isLoading} dataSource={data?.items ?? []}
        pagination={{ current: page, pageSize: 25, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false, hideOnSinglePage: true }}
        locale={{ emptyText: "No transfers found." }}
        expandable={{ expandedRowRender: (t) => <Details transfer={t} /> }}
        columns={[
          { title: "No.", dataIndex: "transferNumber" },
          { title: "Consumer", key: "c", render: (_, t) => (<><Link to="/consumers/$id" params={{ id: t.consumerId }}>{t.consumerName}</Link><br /><span className="text-gray-500">{t.accountNo}</span></>) },
          { title: "From", key: "f", render: (_, t) => (<>{t.fromAddress ?? "No address"}<br /><span className="text-gray-500">{t.fromRouteName}</span></>) },
          { title: "To", key: "t", render: (_, t) => (t.kind === "Relocation" ? KIND_LABEL.Relocation : <>{t.toAddress}<br /><span className="text-gray-500">{t.toRouteName}</span></>) },
          { title: "Status", dataIndex: "status", render: (v: TransferStatus) => <Tag color={STATUS_COLOR[v]}>{STATUS_LABEL[v]}</Tag> },
          { title: "Unpaid", key: "p", align: "right", render: (_, t) => (t.owed + t.chargesOpen > 0 ? formatMoney(t.owed + t.chargesOpen, currency) : "—") },
          { title: "Asked", dataIndex: "requestedAt", render: (v: string, t) => (<>{formatDate(v)}<br /><span className="text-gray-500">{t.requestedBy}</span></>) },
          { title: "", key: "x", render: (_, t) => <TransferActions transfer={t} /> },
        ]} />
    </Card>
  );
}

function chargeTag(t: Transfer, c: TransferCharge) {
  if (t.status !== "Approved" && t.status !== "Completed") return "—";
  return c.paid ? <Tag color="green">Paid</Tag> : <Tag color="red">Open</Tag>;
}

function Details({ transfer: t }: { transfer: Transfer }) {
  const currency = useCurrency();
  const open = t.status === "ForInspection" || t.status === "ForApproval" || t.status === "Approved";
  return (
    <div className="flex flex-col gap-3">
      {STEP[t.status] !== undefined && (
        <Steps size="small" current={STEP[t.status]} items={[{ title: "Inspected" }, { title: "Approved" }, { title: "Paid and moved" }]} />
      )}
      {t.status === "Approved" && t.blockers.length > 0 && <Alert type="info" showIcon message={t.blockers.join(" ")} />}
      {open && t.missingDocuments.length > 0 && <Alert type="warning" showIcon message={`Not on file yet: ${t.missingDocuments.join(", ")}`} />}
      <div>Reason: {t.reason}{t.appliedBy && ` · Applied by ${t.appliedBy}`}{t.wantedOn && ` · Not before ${formatDate(t.wantedOn)}`}</div>
      {t.unpaidException && <div>Asked to move with {formatMoney(t.owedWhenRequested, currency)} unpaid: {t.unpaidException}</div>}
      {t.documents.length > 0 && <div>On file: {t.documents.join(", ")}</div>}
      {t.inspectionNotes && <div>Inspection ({formatDate(t.inspectedOn)}, {t.inspectedBy}): {t.inspectionNotes}</div>}
      {t.decisionReason && <div>Reason of the decision: {t.decisionReason}</div>}
      {t.movedOn && (
        <div>
          Moved on {formatDate(t.movedOn)}, recorded by {t.movedBy}.
          {t.moveReading !== null && ` Reading at the old place: ${formatReading(t.moveReading)}.`}
          {t.unreadableReason && ` The meter could not be read: ${t.unreadableReason}.`}
          {t.lastCharge !== null && t.lastCharge > 0 && ` Last usage ${formatReading(t.lastUsage)} m³, ${formatMoney(t.lastCharge, currency)}.`}
          {t.newMeterNo && ` New meter: ${t.newMeterNo}.`}
          {t.moveNotes && ` ${t.moveNotes}`}
        </div>
      )}
      <Table size="small" pagination={false} rowKey="id" dataSource={t.charges} locale={{ emptyText: "No charges on this transfer." }}
        columns={[
          { title: "Charge", dataIndex: "description" },
          { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Paid", key: "p", render: (_, c) => chargeTag(t, c) },
        ]} />
    </div>
  );
}

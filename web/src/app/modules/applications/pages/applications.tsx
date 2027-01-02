import { useState } from "react";
import { Alert, Card, Input, Select, Steps, Table, Tag } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { DollarOutlined } from "@ant-design/icons";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { ApplicationActions, canAskForWaiver } from "../components/application-actions";
import { ApplyModal } from "../components/apply-modal";
import { useApplications } from "../hooks/use-application-queries";
import type { Application, ApplicationFee, ApplicationStatus } from "../models/application.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";

const waiting = (a: Application) => a.feeWaiver?.status === "Pending" || a.feeWaiver?.status === "PartlyApproved";

/** Why the meter can't go in yet, and what to do: pay at the cashier, or a waiver with approval. */
function FeesNote({ application: a, canWaive }: { application: Application; canWaive: boolean }) {
  const currency = useCurrency();
  if (a.status !== "Approved" || a.feesPaid) return null;
  const open = formatMoney(a.feesOpen, currency);
  if (waiting(a))
    return <Alert type="warning" showIcon message={`A fee waiver of ${formatMoney(a.feeWaiver!.amount, currency)} is waiting for approval (asked by ${a.feeWaiver!.requestedBy}).`}
      description={`Once it is approved, the waived fees are closed and Install meter appears. Anything not waived (${open} open now, waiver not counted) is still paid at the cashier.`} />;
  return <Alert type="info" showIcon message={`The consumer must pay the fees at the cashier (${open} open) before the meter can be installed.`}
    description={canAskForWaiver(a) && canWaive ? "For a consumer with an exception, use Waive fees: the waiver is a credit memo and needs approval before the meter can go in." : "Install meter appears here once the fees are paid."} />;
}

function WaiverLine({ application: a }: { application: Application }) {
  const currency = useCurrency();
  const w = a.feeWaiver;
  if (!w || waiting(a)) return null;
  if (w.status === "Approved") return <div>Fees waived: {formatMoney(w.amount, currency)}, credit memo {w.memoNumber}, approved by {w.decidedBy}. {w.reason}</div>;
  if (w.status === "Rejected") return <div>Fee waiver of {formatMoney(w.amount, currency)} rejected by {w.decidedBy}: {w.decisionReason}</div>;
  return null;
}

function feeTag(a: Application, f: ApplicationFee) {
  if (!a.consumerId) return "—";
  if (f.waiver === "Waived") return <Tag color="purple">Waived</Tag>;
  if (f.paid) return <Tag color="green">Paid</Tag>;
  if (f.waiver === "Pending") return <Tag color="gold">Waiver pending</Tag>;
  return <Tag color="red">Open</Tag>;
}

const STATUS_COLOR: Record<ApplicationStatus, string> = {
  Applied: "gold", Inspected: "blue", Approved: "cyan", Installed: "geekblue", Completed: "green", Rejected: "red", Cancelled: "default",
};

/** Where an application is on the way to a working connection. */
const STEP: Partial<Record<ApplicationStatus, number>> = { Applied: 0, Inspected: 1, Approved: 2, Installed: 3, Completed: 4 };

export default function Applications() {
  const navigate = useNavigate();
  // "Apply for a new connection" on a consumer's page: the application opens with that consumer chosen.
  const { existingConsumer } = useSearch({ strict: false }) as { existingConsumer?: string };
  const [applying, setApplying] = useState(!!existingConsumer);
  const close = () => {
    setApplying(false);
    // The next application, or a reload, starts blank.
    if (existingConsumer) void navigate({ to: "/applications", search: {}, replace: true } as never);
  };
  return (
    <>
      <PageHeader title="New connections" subtitle="Apply, inspect, approve, pay the fees, install the meter, activate. Approval creates the account and charges the fees. The consumer pays them at the cashier before the meter is installed, or they are waived with approval."
        actions={
          <>
            <PermissionGate permission="waterworks:Service Application:Manage"><Button icon={<DollarOutlined />} onClick={() => void navigate({ to: "/charges/$tab", params: { tab: "connection-fees" } })}>Connection fees</Button></PermissionGate>
            <PermissionGate permission="waterworks:Service Application:Create"><Button type="primary" onClick={() => setApplying(true)}>New application</Button></PermissionGate>
          </>
        } />
      <List />
      <ApplyModal open={applying} existingConsumerId={existingConsumer} onClose={close} />
    </>
  );
}

function List() {
  const currency = useCurrency();
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<string | undefined>("Open");
  const [page, setPage] = useState(1);
  const { data, isLoading } = useApplications({ search: search || undefined, status, page, pageSize: 25 });
  const canWaive = useHasPermission("waterworks:Adjustment:Request");
  return (
    <Card>
      <div className="mb-4 flex flex-wrap gap-2">
        <Input.Search allowClear className="w-64" placeholder="Name, application or account number" onSearch={(v) => { setSearch(v); setPage(1); }} />
        <Select allowClear placeholder="Any status" className="w-44" value={status} onChange={(v) => { setStatus(v); setPage(1); }}
          options={[{ value: "Open", label: "In progress" }, ...(["Applied", "Inspected", "Approved", "Installed", "Completed", "Rejected", "Cancelled"] as const).map((s) => ({ value: s, label: s }))]} />
      </div>
      <FitTable<Application> rowKey="id" loading={isLoading} dataSource={data?.items ?? []}
        pagination={{ current: page, pageSize: 25, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false, hideOnSinglePage: true }}
        locale={{ emptyText: "No applications found." }}
        expandable={{
          expandedRowRender: (a) => (
            <div className="flex flex-col gap-3">
              {STEP[a.status] !== undefined && (
                <Steps size="small" current={STEP[a.status]} items={[{ title: "Applied" }, { title: "Inspected" }, { title: "Approved" }, { title: "Meter installed" }, { title: "Active" }]} />
              )}
              {a.existingConsumerId && (
                <div>
                  Another connection of account <Link to="/consumers/$id" params={{ id: a.existingConsumerId }}>{a.existingAccountNo}</Link>
                  {a.consumerId ? "." : ". The new account is linked to it on approval."}
                </div>
              )}
              {a.decisionReason && <div>Reason: {a.decisionReason}</div>}
              {a.inspectionNotes && <div>Inspection ({formatDate(a.inspectedOn)}, {a.inspectedBy}): {a.inspectionNotes}</div>}
              {a.meterNo && <div>Meter {a.meterNo}, installed {formatDate(a.installedOn)} at reading {a.initialReading}</div>}
              <FeesNote application={a} canWaive={canWaive} />
              <WaiverLine application={a} />
              <Table size="small" pagination={false} rowKey="id" dataSource={a.fees} locale={{ emptyText: "No fees on this application." }}
                columns={[
                  { title: "Fee", dataIndex: "description", render: (v: string, f) => `${v}${f.isDeposit ? " (deposit)" : ""}` },
                  { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
                  { title: "Paid", dataIndex: "paid", render: (_: boolean, f) => feeTag(a, f) },
                ]} />
            </div>
          ),
        }}
        columns={[
          { title: "No.", dataIndex: "applicationNumber" },
          { title: "Applicant", key: "n", render: (_, a) => (<>{a.applicantName}{a.vatExempt && <Tag className="ml-2">VAT exempt</Tag>}<br /><span className="text-gray-500">{a.address ?? "No address"}</span></>) },
          { title: "Class · route", key: "c", render: (_, a) => `${a.classificationName} · ${a.routeName}${a.afterConsumerName ? `, after ${a.afterConsumerName}` : ""}` },
          { title: "Status", dataIndex: "status", render: (v: ApplicationStatus) => <Tag color={STATUS_COLOR[v]}>{v}</Tag> },
          { title: "Fees", key: "f", render: (_, a) => (a.feesTotal === 0 ? "None" : a.status === "Approved" || a.status === "Installed" || a.status === "Completed" ? (a.feesPaid ? <Tag color="green">Paid</Tag> : <><Tag color="red">{formatMoney(a.feesOpen, currency)} open</Tag>{waiting(a) && <Tag color="gold">Waiver pending</Tag>}</>) : formatMoney(a.feesTotal, currency)) },
          { title: "Account", key: "a", render: (_, a) => (a.consumerId ? <Link to="/consumers/$id" params={{ id: a.consumerId }}>{a.accountNo}</Link> : "—") },
          { title: "Taken by", dataIndex: "requestedBy" },
          { title: "", key: "x", render: (_, a) => <ApplicationActions application={a} /> },
        ]} />
    </Card>
  );
}

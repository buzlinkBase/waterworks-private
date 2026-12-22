import { useState } from "react";
import { Card, Input, Select, Steps, Table, Tabs, Tag } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { EditOutlined } from "@ant-design/icons";
import { Link } from "@tanstack/react-router";
import { ActiveTag } from "@/shared/components/active-tag";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { ApplicationActions } from "../components/application-actions";
import { ApplyModal } from "../components/apply-modal";
import { FeeModal } from "../components/fee-modal";
import { useApplications, useFees } from "../hooks/use-application-queries";
import type { Application, ApplicationStatus, Fee } from "../models/application.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const STATUS_COLOR: Record<ApplicationStatus, string> = {
  Applied: "gold", Inspected: "blue", Approved: "cyan", Installed: "geekblue", Completed: "green", Rejected: "red", Cancelled: "default",
};

/** Where an application is on the way to a working connection. */
const STEP: Partial<Record<ApplicationStatus, number>> = { Applied: 0, Inspected: 1, Approved: 2, Installed: 3, Completed: 4 };

export default function Applications() {
  const [applying, setApplying] = useState(false);
  const [editing, setEditing] = useState<Fee | null | undefined>(undefined);
  return (
    <>
      <PageHeader title="New connections" subtitle="Apply, inspect, approve, pay the fees, install the meter, activate. Approval creates the account and charges the fees; the consumer pays them at the cashier."
        actions={<PermissionGate permission="waterworks:Service Application:Create"><Button type="primary" onClick={() => setApplying(true)}>New application</Button></PermissionGate>} />
      <Tabs items={[
        { key: "list", label: "Applications", children: <List /> },
        { key: "fees", label: "Fee schedule", children: <Fees onEdit={setEditing} onNew={() => setEditing(null)} /> },
      ]} />
      <ApplyModal open={applying} onClose={() => setApplying(false)} />
      <FeeModal open={editing !== undefined} fee={editing ?? null} onClose={() => setEditing(undefined)} />
    </>
  );
}

function List() {
  const currency = useCurrency();
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<string | undefined>("Open");
  const [page, setPage] = useState(1);
  const { data, isLoading } = useApplications({ search: search || undefined, status, page, pageSize: 25 });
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
              {a.decisionReason && <div>Reason: {a.decisionReason}</div>}
              {a.inspectionNotes && <div>Inspection ({formatDate(a.inspectedOn)}, {a.inspectedBy}): {a.inspectionNotes}</div>}
              {a.meterNo && <div>Meter {a.meterNo}, installed {formatDate(a.installedOn)} at reading {a.initialReading}</div>}
              <Table size="small" pagination={false} rowKey="description" dataSource={a.fees} locale={{ emptyText: "No fees on this application." }}
                columns={[
                  { title: "Fee", dataIndex: "description", render: (v: string, f) => `${v}${f.isDeposit ? " (deposit)" : ""}` },
                  { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
                  { title: "Paid", dataIndex: "paid", render: (v: boolean) => (a.consumerId ? (v ? <Tag color="green">Paid</Tag> : <Tag color="red">Open</Tag>) : "—") },
                ]} />
            </div>
          ),
        }}
        columns={[
          { title: "No.", dataIndex: "applicationNumber" },
          { title: "Applicant", key: "n", render: (_, a) => (<>{a.applicantName}<br /><span className="text-gray-500">{a.address ?? "No address"}</span></>) },
          { title: "Class · route", key: "c", render: (_, a) => `${a.classificationName} · ${a.routeName}` },
          { title: "Status", dataIndex: "status", render: (v: ApplicationStatus) => <Tag color={STATUS_COLOR[v]}>{v}</Tag> },
          { title: "Fees", key: "f", render: (_, a) => (a.feesTotal === 0 ? "None" : a.status === "Approved" || a.status === "Installed" || a.status === "Completed" ? (a.feesPaid ? <Tag color="green">Paid</Tag> : <Tag color="red">{formatMoney(a.feesOpen, currency)} open</Tag>) : formatMoney(a.feesTotal, currency)) },
          { title: "Account", key: "a", render: (_, a) => (a.consumerId ? <Link to="/consumers/$id" params={{ id: a.consumerId }}>{a.accountNo}</Link> : "—") },
          { title: "Taken by", dataIndex: "requestedBy" },
          { title: "", key: "x", render: (_, a) => <ApplicationActions application={a} /> },
        ]} />
    </Card>
  );
}

function Fees({ onEdit, onNew }: { onEdit: (f: Fee) => void; onNew: () => void }) {
  const currency = useCurrency();
  const { data, isLoading } = useFees();
  return (
    <Card extra={<PermissionGate permission="waterworks:Service Application:Manage"><Button type="primary" onClick={onNew}>New fee</Button></PermissionGate>}>
      <Table<Fee> rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={false}
        locale={{ emptyText: "No fees yet. Add the connection fee, the meter and any deposit that new connections pay." }}
        columns={[
          { title: "Code", dataIndex: "code" },
          { title: "Name", dataIndex: "name" },
          { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Kind", dataIndex: "isDeposit", render: (v: boolean) => (v ? <Tag color="purple">Deposit</Tag> : <Tag>Fee</Tag>) },
          { title: "For", dataIndex: "classificationName", render: (v: string | null) => v ?? "Everyone" },
          { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
          { title: "", key: "a", render: (_, f) => <PermissionGate permission="waterworks:Service Application:Manage"><IconAction title="Change" icon={<EditOutlined />} write onClick={() => onEdit(f)} /></PermissionGate> },
        ]} />
    </Card>
  );
}

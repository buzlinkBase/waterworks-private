import { useState } from "react";
import { Card, Input, Select, Table, Tabs, Tag } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { ActiveTag } from "@/shared/components/active-tag";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { EnrollModal } from "../components/enroll-modal";
import { EnrollmentActions } from "../components/enrollment-actions";
import { TypeModal } from "../components/type-modal";
import { useDiscountTypes, useEnrollments } from "../hooks/use-discount-queries";
import type { DiscountType, Enrollment, EnrollmentStatus } from "../models/discount.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const STATUS_COLOR: Record<EnrollmentStatus, string> = { Pending: "gold", Approved: "green", Rejected: "default", Revoked: "red", Expired: "orange" };

export default function Discounts() {
  const [enrolling, setEnrolling] = useState(false);
  const [editing, setEditing] = useState<DiscountType | null | undefined>(undefined);
  return (
    <>
      <PageHeader title="Discounts" subtitle="Senior citizen, lifeline and other discounts: who is enrolled, with which documents, until when. Billing applies a discount only while it is approved and in date." />
      <Tabs items={[
        {
          key: "enrollments", label: "Enrollments",
          children: <Enrollments onNew={() => setEnrolling(true)} />,
        },
        {
          key: "types", label: "Discount types",
          children: <Types onEdit={setEditing} onNew={() => setEditing(null)} />,
        },
      ]} />
      <EnrollModal open={enrolling} onClose={() => setEnrolling(false)} />
      <TypeModal open={editing !== undefined} type={editing ?? null} onClose={() => setEditing(undefined)} />
    </>
  );
}

function Enrollments({ onNew }: { onNew: () => void }) {
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<string | undefined>();
  const [endingSoon, setEndingSoon] = useState(false);
  const [page, setPage] = useState(1);
  const { data, isLoading } = useEnrollments({ search: search || undefined, status, endingSoon: endingSoon || undefined, page, pageSize: 25 });
  return (
    <Card>
      <div className="mb-4 flex flex-wrap items-center gap-2">
        <Input.Search allowClear className="w-64" placeholder="Name or account number" onSearch={(v) => { setSearch(v); setPage(1); }} />
        <Select allowClear placeholder="Any status" className="w-40" value={status} onChange={(v) => { setStatus(v); setPage(1); }}
          options={["Pending", "Approved", "Expired", "Rejected", "Revoked"].map((s) => ({ value: s, label: s }))} />
        <Button type={endingSoon ? "primary" : "default"} onClick={() => { setEndingSoon(!endingSoon); setPage(1); }}>Ending within 30 days</Button>
        <PermissionGate permission="waterworks:Discount:Request"><Button type="primary" className="ml-auto" onClick={onNew}>New application</Button></PermissionGate>
      </div>
      <FitTable<Enrollment> rowKey="id" loading={isLoading} dataSource={data?.items ?? []}
        pagination={{ current: page, pageSize: 25, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false, hideOnSinglePage: true }}
        locale={{ emptyText: "No enrollments found." }}
        columns={[
          { title: "Consumer", key: "c", render: (_, r) => `${r.consumerName} · ${r.accountNo}` },
          { title: "Discount", dataIndex: "typeName" },
          { title: "Status", dataIndex: "status", render: (v: EnrollmentStatus, r) => <Tag color={STATUS_COLOR[v]} title={r.decisionReason ?? undefined}>{v}</Tag> },
          { title: "Valid", key: "v", render: (_, r) => (r.validFrom ? `${formatDate(r.validFrom)} – ${formatDate(r.validTo)}` : "—") },
          { title: "Renewal", key: "d", render: (_, r) => (r.daysLeft === null ? "—" : r.daysLeft < 0 ? <Tag color="orange">Lapsed {-r.daysLeft} days ago</Tag> : r.endsSoon ? <Tag color="gold">{r.daysLeft} days left</Tag> : `${r.daysLeft} days`) },
          { title: "Documents", key: "doc", render: (_, r) => (r.requiredDocuments.length === 0 ? "None needed" : r.missingDocuments.length === 0 ? <Tag color="green">Complete</Tag> : <Tag color="red">Missing {r.missingDocuments.length}</Tag>) },
          { title: "Asked by", dataIndex: "requestedBy" },
          { title: "", key: "a", render: (_, r) => <EnrollmentActions enrollment={r} /> },
        ]} />
    </Card>
  );
}

function Types({ onEdit, onNew }: { onEdit: (t: DiscountType) => void; onNew: () => void }) {
  const currency = useCurrency();
  const { data, isLoading } = useDiscountTypes();
  return (
    <Card extra={<PermissionGate permission="waterworks:Discount:Manage"><Button type="primary" onClick={onNew}>New discount</Button></PermissionGate>}>
      <Table<DiscountType> rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={false} scroll={{ x: "max-content" }}
        locale={{ emptyText: "No discounts yet. Add the ones this location gives, for example Senior citizen: 5%, up to 30 m³." }}
        columns={[
          { title: "Code", dataIndex: "code" },
          { title: "Name", dataIndex: "name" },
          { title: "Takes off", key: "v", render: (_, t) => (t.method === "Percent" ? `${t.value}% of the water charge` : `${formatMoney(t.value, currency)} off the water charge`) },
          { title: "Up to", dataIndex: "maxConsumption", render: (v: number | null) => (v === null ? "Any use" : `${v} m³`) },
          { title: "Documents", dataIndex: "requiredDocuments", render: (v: string[]) => (v.length ? v.join(", ") : "None") },
          { title: "Lasts", dataIndex: "validityMonths", render: (v: number) => `${v} months` },
          { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
          { title: "", key: "a", render: (_, t) => <PermissionGate permission="waterworks:Discount:Manage"><Button size="small" onClick={() => onEdit(t)}>Change</Button></PermissionGate> },
        ]} />
    </Card>
  );
}

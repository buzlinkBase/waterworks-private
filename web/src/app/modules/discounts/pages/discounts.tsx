import { useState } from "react";
import { Link } from "@tanstack/react-router";
import { Card, Input, Select, Tag } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { PageHeader } from "@/shared/components/page-header";
import { formatDate } from "@/shared/utils/format";
import { EnrollModal } from "../components/enroll-modal";
import { EnrollmentActions } from "../components/enrollment-actions";
import { useEnrollments } from "../hooks/use-discount-queries";
import type { Enrollment, EnrollmentStatus } from "../models/discount.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const STATUS_COLOR: Record<EnrollmentStatus, string> = { Pending: "gold", Approved: "green", Rejected: "default", Revoked: "red", Expired: "orange" };

export default function Discounts() {
  const [enrolling, setEnrolling] = useState(false);
  return (
    <>
      <PageHeader title="Discount enrollments"
        subtitle="Who gets a discount, with which documents, until when. Billing applies a discount only while it is approved and in date. The discount types themselves are set up under Setup → Charges."
        actions={
          <>
            <PermissionGate permission="waterworks:Discount:View"><Link to="/charges/$tab" params={{ tab: "discounts" }}>Discount types</Link></PermissionGate>
            <ImportButton kinds={["consumer-discounts"]} />
          </>
        } />
      <Enrollments onNew={() => setEnrolling(true)} />
      <EnrollModal open={enrolling} onClose={() => setEnrolling(false)} />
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
          { title: "Consumer", key: "c", render: (_, r) => `${r.consumerName} · ${r.accountNo}${r.beneficiaryName ? ` (for ${r.beneficiaryName})` : ""}` },
          { title: "Discount", dataIndex: "typeName", render: (v: string, r) => <>{v}{r.noVat && <Tag className="ml-2">No E-VAT</Tag>}</> },
          { title: "ID number", dataIndex: "idNumber", render: (v: string | null) => v ?? "—" },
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

import { useState } from "react";
import { Card, Input, Modal, Select, Tag, Tooltip } from "antd";
import { CloseCircleOutlined } from "@ant-design/icons";
import { useSearch } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { BillLink } from "@/app/modules/billing/components/bill-link";
import { DecisionButtons, declineWord } from "@/app/modules/approvals/components/decision-buttons";
import { RequestModal } from "../components/request-modal";
import { useAdjustments, useApproveAdjustment, useCancelAdjustment, useRejectAdjustment } from "../hooks/use-adjustment-queries";
import { CATEGORY_LABEL, type Adjustment, type AdjustmentStatus, type MemoKind } from "../models/adjustment.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const STATUS_COLOR: Record<AdjustmentStatus, string> = { Pending: "gold", PartlyApproved: "orange", Approved: "green", Rejected: "red", Cancelled: "default" };

export default function Adjustments() {
  const currency = useCurrency();
  const [search, setSearch] = useState("");
  const asked = (useSearch({ strict: false }) as { status?: string }).status;
  const [status, setStatus] = useState<AdjustmentStatus | undefined>(asked && asked in STATUS_COLOR ? asked as AdjustmentStatus : undefined);
  const [kind, setKind] = useState<MemoKind | undefined>();
  const [page, setPage] = useState(1);
  const [asking, setAsking] = useState(false);
  const [rejecting, setRejecting] = useState<Adjustment | null>(null);
  const [reason, setReason] = useState("");
  const { data, isLoading } = useAdjustments({ search: search || undefined, status, kind, page, pageSize: 25 });
  const approve = useApproveAdjustment();
  const reject = useRejectAdjustment();
  const cancel = useCancelAdjustment();

  return (
    <>
      <PageHeader title="Adjustments" subtitle="Credit and debit memos. A bill is never edited: a correction is a numbered memo that takes effect once approved."
        actions={<PermissionGate permission="waterworks:Adjustment:Request"><Button type="primary" onClick={() => setAsking(true)}>New memo</Button></PermissionGate>} />
      <Card>
        <div className="mb-4 flex flex-wrap gap-2">
          <Input.Search allowClear className="w-64" placeholder="Name, account or memo number" onSearch={(v) => { setSearch(v); setPage(1); }} />
          <Select allowClear placeholder="Any status" className="w-36" value={status} onChange={(v) => { setStatus(v); setPage(1); }}
            options={(["Pending", "PartlyApproved", "Approved", "Rejected", "Cancelled"] as const).map((s) => ({ value: s, label: s === "PartlyApproved" ? "Needs next approval" : s }))} />
          <Select allowClear placeholder="Credit or debit" className="w-36" value={kind} onChange={(v) => { setKind(v); setPage(1); }}
            options={[{ value: "Credit", label: "Credit memos" }, { value: "Debit", label: "Debit memos" }]} />
        </div>
        <FitTable<Adjustment> rowKey="id" loading={isLoading} dataSource={data?.items ?? []}
          pagination={{ current: page, pageSize: 25, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false, hideOnSinglePage: true }}
          locale={{ emptyText: "No adjustments found." }}
          columns={[
            { title: "Memo", dataIndex: "memoNumber", render: (v: string | null) => v ?? "—" },
            { title: "Consumer", key: "c", render: (_, r) => `${r.consumerName} · ${r.accountNo}` },
            { title: "Kind", key: "k", render: (_, r) => <Tag color={r.kind === "Credit" ? "green" : "volcano"}>{r.kind}</Tag> },
            { title: "Because of", dataIndex: "category", render: (v: Adjustment["category"]) => CATEGORY_LABEL[v] },
            { title: "Bill", dataIndex: "billNumber", render: (v: string | null, r) => (r.billId ? <BillLink billId={r.billId}>{v}</BillLink> : "—") },
            { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
            { title: "Reason", dataIndex: "reason", ellipsis: true, width: 240, render: (v: string, r) => <Tooltip title={r.decisionReason ? `${v} (declined: ${r.decisionReason})` : v}>{v}</Tooltip> },
            { title: "Status", dataIndex: "status", render: (v: AdjustmentStatus, r) => <Tag color={STATUS_COLOR[v]} title={r.firstApprovedBy ? `First approved by ${r.firstApprovedBy}` : undefined}>{v === "PartlyApproved" ? "Needs next approval" : v}</Tag> },
            { title: "Asked by", dataIndex: "requestedBy" },
            {
              title: "", key: "a", render: (_, r) => r.status !== "Pending" && r.status !== "PartlyApproved" ? null : (
                <RowActions>
                  {r.isMine && <PermissionGate permission="waterworks:Adjustment:Request"><IconAction title="Cancel request" icon={<CloseCircleOutlined />} write onClick={() => cancel.mutate(r.id)} /></PermissionGate>}
                  <PermissionGate permission="waterworks:Adjustment:Approve">
                    <DecisionButtons approval={r.approval} loading={approve.isPending} onApprove={(note) => approve.mutate({ id: r.id, note })} onReject={() => setRejecting(r)} />
                  </PermissionGate>
                </RowActions>
              ),
            },
          ]} />
      </Card>
      <RequestModal open={asking} onClose={() => setAsking(false)} />
      <Modal open={!!rejecting} title={rejecting ? `${declineWord(rejecting.approval)} the ${rejecting.kind.toLowerCase()} memo for ${rejecting.consumerName}` : ""} okText={rejecting ? declineWord(rejecting.approval) : "Reject"} onCancel={() => setRejecting(null)} afterClose={() => setReason("")}
        okButtonProps={{ danger: true, disabled: !reason.trim(), loading: reject.isPending }}
        onOk={async () => { await reject.mutateAsync({ id: rejecting!.id, reason: reason.trim() }); setRejecting(null); }}>
        <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Why? (required)" value={reason} onChange={(e) => setReason(e.target.value)} />
      </Modal>
    </>
  );
}

import { useState } from "react";
import { Card, Input, Modal, Select, Switch, Tag } from "antd";
import { useNavigate } from "@tanstack/react-router";
import { ArrowRightOutlined, SwapOutlined } from "@ant-design/icons";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { useAuthUser } from "@onepunch/core/auth/use-auth-user";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useApprovalOptions, useInbox, useReassign } from "../hooks/use-approval-queries";
import type { ApprovalItem, ApprovalType } from "../models/approval.model";

const TYPE_LABEL: Record<ApprovalItem["type"], string> = { Adjustment: "Memo", Discount: "Discount", Connection: "New connection", Disconnection: "Disconnection", Transfer: "Transfer", JobOrder: "Job order" };

function waiting(hours: number): string {
  if (hours < 1) return "Just now";
  if (hours < 48) return `${hours} hour${hours === 1 ? "" : "s"}`;
  return `${Math.floor(hours / 24)} days`;
}

export default function ApprovalInbox() {
  useAuthUser();
  const navigate = useNavigate();
  const manages = authStorage.hasAnyRole("Owner", "Admin");
  const currency = useCurrency();
  const [all, setAll] = useState(false);
  const [moving, setMoving] = useState<ApprovalItem | null>(null);
  const { data, isLoading } = useInbox(all);
  return (
    <>
      <PageHeader title="Approvals inbox" subtitle="What is waiting for you to decide, overdue first."
        actions={
          <span className="flex items-center gap-3">
            {data && data.overdue > 0 && <Tag color="red">{data.overdue} overdue</Tag>}
            {manages && <label className="flex items-center gap-2"><Switch checked={all} onChange={setAll} /> Show everything waiting</label>}
          </span>
        } />
      <Card>
        <FitTable<ApprovalItem> rowKey={(r) => `${r.type}-${r.id}`} loading={isLoading} dataSource={data?.items ?? []} pagination={{ pageSize: 25, hideOnSinglePage: true }}
          locale={{ emptyText: all ? "Nothing is waiting." : "Nothing is waiting for you." }}
          columns={[
            { title: "What", key: "w", render: (_, r) => (<><strong>{r.title}</strong><br /><span className="text-gray-500">{r.detail}</span></>) },
            { title: "Type", dataIndex: "type", render: (v: ApprovalItem["type"]) => <Tag>{TYPE_LABEL[v]}</Tag> },
            { title: "Amount", dataIndex: "amount", align: "right", render: (v: number | null) => (v === null ? "—" : formatMoney(v, currency)) },
            { title: "Step", dataIndex: "step" },
            { title: "Waiting for", key: "f", render: (_, r) => r.waitingFor.join(", ") },
            { title: "Asked by", dataIndex: "requestedBy" },
            { title: "Waiting", key: "t", render: (_, r) => <Tag color={r.overdue ? "red" : "default"}>{waiting(r.waitingHours)}{r.overdue ? " · overdue" : ""}</Tag> },
            {
              title: "", key: "a", render: (_, r) => (
                <RowActions>
                  <IconAction title="Open" icon={<ArrowRightOutlined />} onClick={() => void navigate({ to: (r.type === "JobOrder" ? `${r.path}/${r.id}` : r.path) as "/adjustments" })} />
                  {manages && <IconAction title="Reassign" icon={<SwapOutlined />} write onClick={() => setMoving(r)} />}
                </RowActions>
              ),
            },
          ]} />
      </Card>
      {moving && <ReassignModal item={moving} onClose={() => setMoving(null)} />}
    </>
  );
}

function ReassignModal({ item, onClose }: { item: ApprovalItem; onClose: () => void }) {
  const { data: options } = useApprovalOptions();
  const reassign = useReassign();
  const [userId, setUserId] = useState<string>();
  const [note, setNote] = useState("");
  const type: ApprovalType = item.type === "Adjustment" ? "Memo" : item.type;
  return (
    <Modal open title={`Reassign: ${item.title}`} okText="Reassign" onCancel={onClose}
      okButtonProps={{ disabled: !userId, loading: reassign.isPending }}
      onOk={async () => { await reassign.mutateAsync({ type: item.type, id: item.id, userId: userId!, note: note.trim() || null }); onClose(); }}>
      <p className="mt-0 text-gray-500">Only the person you choose can approve this step.</p>
      <Select className="mb-3 w-full" showSearch optionFilterProp="label" placeholder="Who decides it" value={userId} onChange={setUserId}
        options={(options?.members ?? []).filter((m) => m.types.includes(type)).map((m) => ({ value: m.userId, label: m.name }))} />
      <Input.TextArea rows={2} maxLength={500} placeholder="Note (optional)" value={note} onChange={(e) => setNote(e.target.value)} />
    </Modal>
  );
}

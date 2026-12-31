import { useState } from "react";
import { Link } from "@tanstack/react-router";
import { Card, Checkbox, Tag } from "antd";
import { CheckCircleOutlined, PlusOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { BillLink } from "@/app/modules/billing/components/bill-link";
import { SettingsLink } from "@/app/modules/settings/components/settings-link";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { useDisputes, type Dispute } from "./dispute.api";
import { isWaiting } from "./dispute-outcome";
import { RecordDisputeModal } from "./record-dispute-modal";
import { ResolveDisputeModal } from "./resolve-dispute-modal";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const COLOR = { Open: "orange", Resolved: "green", Withdrawn: "default" } as const;

export default function DisputesPage() {
  const currency = useCurrency();
  const [openOnly, setOpenOnly] = useState(true);
  const { data, isLoading } = useDisputes(openOnly);
  const [raising, setRaising] = useState(false);
  const [resolving, setResolving] = useState<Dispute | null>(null);

  return (
    <>
      <PageHeader
        title="Bill disputes"
        subtitle="A consumer contests a posted bill. While it is open, the rules may hold its penalty and disconnection."
        actions={<><SettingsLink section="disputes" /><PermissionGate permission="waterworks:Dispute:Raise"><Button type="primary" icon={<PlusOutlined />} onClick={() => setRaising(true)}>Record a dispute</Button></PermissionGate></>}
      />
      <Card>
        <Checkbox checked={openOnly} onChange={(e) => setOpenOnly(e.target.checked)} className="mb-3">Open only</Checkbox>
        <FitTable<Dispute> rowKey="id" size="small" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 20, hideOnSinglePage: true }}
          columns={[
            { title: "Bill", dataIndex: "billNumber", render: (v: string, r) => <BillLink billId={r.billId}>{v}</BillLink> },
            { title: "Consumer", render: (_, r) => <Link to="/consumers/$id" params={{ id: r.consumerId }}>{r.accountNo} · {r.consumerName}</Link> },
            { title: "Amount", dataIndex: "billAmount", align: "right", render: (v: number) => formatMoney(v, currency) },
            { title: "Reason", dataIndex: "reason" },
            { title: "Status", dataIndex: "status", render: (v: Dispute["status"], r) => isWaiting(r) ? <Tag color="gold">Waiting for approval</Tag> : <Tag color={COLOR[v]}>{v}</Tag> },
            { title: "Memo", key: "memo", render: (_, r) => <MemoCell dispute={r} /> },
            { title: "Raised", dataIndex: "raisedAt", render: formatDate },
            { title: "Outcome", dataIndex: "outcome", render: (v: string | null) => v ?? "" },
            {
              title: "", key: "act", render: (_, r) => r.status === "Open" && !isWaiting(r) && (
                <PermissionGate permission="waterworks:Dispute:Resolve"><IconAction title="Resolve" icon={<CheckCircleOutlined />} write onClick={() => setResolving(r)} /></PermissionGate>
              ),
            },
          ]} />
      </Card>

      <RecordDisputeModal open={raising} onClose={() => setRaising(false)} />
      {resolving && <ResolveDisputeModal key={resolving.id} dispute={resolving} onClose={() => setResolving(null)} />}
    </>
  );
}

/** The memo settling a dispute: its number once approved, and why when it was turned down. */
function MemoCell({ dispute: { memo } }: { dispute: Dispute }) {
  const currency = useCurrency();
  const canOpen = useHasPermission("waterworks:Adjustment:View");
  if (!memo) return null;
  const text = `${memo.memoNumber ?? `${memo.kind} memo`} · ${formatMoney(memo.amount, currency)}`;
  const declined = memo.status === "Rejected" || memo.status === "Cancelled";
  return (
    <>
      {canOpen ? <Link to="/adjustments">{text}</Link> : text}
      {declined && <div className="text-xs">{memo.status}{memo.decisionReason ? `: ${memo.decisionReason}` : ""}</div>}
    </>
  );
}

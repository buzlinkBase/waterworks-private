import { useState } from "react";
import { Card, Checkbox, Input, Modal, Tag } from "antd";
import { CheckCircleOutlined, PlusOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { SettingsLink } from "@/app/modules/settings/components/settings-link";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { useCloseDispute, useDisputes, type Dispute } from "./dispute.api";
import { RecordDisputeModal } from "./record-dispute-modal";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const COLOR = { Open: "orange", Resolved: "green", Withdrawn: "default" } as const;

export default function DisputesPage() {
  const currency = useCurrency();
  const [openOnly, setOpenOnly] = useState(true);
  const { data, isLoading } = useDisputes(openOnly);
  const close = useCloseDispute();
  const [raising, setRaising] = useState(false);
  const [closing, setClosing] = useState<Dispute | null>(null);
  const [outcome, setOutcome] = useState("");
  const [withdrawn, setWithdrawn] = useState(false);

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
            { title: "Bill", dataIndex: "billNumber" },
            { title: "Consumer", render: (_, r) => `${r.accountNo} · ${r.consumerName}` },
            { title: "Amount", dataIndex: "billAmount", align: "right", render: (v: number) => formatMoney(v, currency) },
            { title: "Reason", dataIndex: "reason" },
            { title: "Status", dataIndex: "status", render: (v: Dispute["status"]) => <Tag color={COLOR[v]}>{v}</Tag> },
            { title: "Raised", dataIndex: "raisedAt", render: formatDate },
            { title: "Outcome", dataIndex: "outcome", render: (v: string | null) => v ?? "" },
            {
              title: "", key: "act", render: (_, r) => r.status === "Open" && (
                <PermissionGate permission="waterworks:Dispute:Resolve"><IconAction title="Close the dispute" icon={<CheckCircleOutlined />} write onClick={() => { setClosing(r); setOutcome(""); setWithdrawn(false); }} /></PermissionGate>
              ),
            },
          ]} />
      </Card>

      <RecordDisputeModal open={raising} onClose={() => setRaising(false)} />
      <Modal open={closing !== null} title={`Close the dispute on ${closing?.billNumber ?? ""}`} onCancel={() => setClosing(null)} okText="Close it"
        confirmLoading={close.isPending} okButtonProps={{ disabled: !outcome.trim() }}
        onOk={async () => { await close.mutateAsync({ id: closing!.id, outcome: outcome.trim(), withdrawn }); setClosing(null); }}>
        <Input.TextArea rows={3} maxLength={500} placeholder="The outcome. Correct the bill with a credit or debit memo if needed." value={outcome} onChange={(e) => setOutcome(e.target.value)} />
        <Checkbox className="mt-2" checked={withdrawn} onChange={(e) => setWithdrawn(e.target.checked)}>The consumer withdrew it</Checkbox>
      </Modal>
    </>
  );
}

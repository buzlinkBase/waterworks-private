import { useState } from "react";
import { Card, Checkbox, Input, Modal, Tabs, Tag, Typography } from "antd";
import { CheckCircleOutlined, PlusOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { useCloseDispute, useDisputeRules, useDisputes, useRaiseDispute, useSaveDisputeRules, type Dispute } from "./dispute.api";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const COLOR = { Open: "orange", Resolved: "green", Withdrawn: "default" } as const;

export default function DisputesPage() {
  const currency = useCurrency();
  const [openOnly, setOpenOnly] = useState(true);
  const { data, isLoading } = useDisputes(openOnly);
  const close = useCloseDispute();
  const raise = useRaiseDispute();
  const canSeeRules = useHasPermission("waterworks:Location Settings:View");
  const [raising, setRaising] = useState(false);
  const [bill, setBill] = useState("");
  const [reason, setReason] = useState("");
  const [closing, setClosing] = useState<Dispute | null>(null);
  const [outcome, setOutcome] = useState("");
  const [withdrawn, setWithdrawn] = useState(false);

  return (
    <>
      <PageHeader
        title="Bill disputes"
        subtitle="A consumer contests a posted bill. While it is open, the rules may hold its penalty and disconnection."
        actions={<PermissionGate permission="waterworks:Dispute:Raise"><Button type="primary" icon={<PlusOutlined />} onClick={() => setRaising(true)}>Record a dispute</Button></PermissionGate>}
      />
      <Tabs items={[
        {
          key: "list", label: "Disputes",
          children: (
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
          ),
        },
        ...(canSeeRules ? [{ key: "rules", label: "Rules", children: <RulesCard /> }] : []),
      ]} />

      <Modal open={raising} title="Record a dispute" onCancel={() => setRaising(false)} okText="Record" confirmLoading={raise.isPending}
        okButtonProps={{ disabled: !bill.trim() || !reason.trim() }}
        onOk={async () => { await raise.mutateAsync({ billNumber: bill.trim(), reason: reason.trim() }); setRaising(false); setBill(""); setReason(""); }}>
        <Typography.Paragraph type="secondary">Enter the number printed on the bill.</Typography.Paragraph>
        <Input placeholder="Bill number, for example B-00000123" value={bill} onChange={(e) => setBill(e.target.value)} className="mb-2" />
        <Input.TextArea rows={3} maxLength={500} placeholder="What the consumer contests" value={reason} onChange={(e) => setReason(e.target.value)} />
      </Modal>
      <Modal open={closing !== null} title={`Close the dispute on ${closing?.billNumber ?? ""}`} onCancel={() => setClosing(null)} okText="Close it"
        confirmLoading={close.isPending} okButtonProps={{ disabled: !outcome.trim() }}
        onOk={async () => { await close.mutateAsync({ id: closing!.id, outcome: outcome.trim(), withdrawn }); setClosing(null); }}>
        <Input.TextArea rows={3} maxLength={500} placeholder="The outcome. Correct the bill with a credit or debit memo if needed." value={outcome} onChange={(e) => setOutcome(e.target.value)} />
        <Checkbox className="mt-2" checked={withdrawn} onChange={(e) => setWithdrawn(e.target.checked)}>The consumer withdrew it</Checkbox>
      </Modal>
    </>
  );
}

function RulesCard() {
  const { data } = useDisputeRules(true);
  const save = useSaveDisputeRules();
  const [draft, setDraft] = useState<{ holdPenalty: boolean; holdDisconnection: boolean } | null>(null);
  const rules = draft ?? data;
  if (!rules) return <Card loading />;
  return (
    <Card className="max-w-xl">
      <div className="flex flex-col gap-2">
        <Checkbox checked={rules.holdPenalty} onChange={(e) => setDraft({ ...rules, holdPenalty: e.target.checked })}>No late-payment penalty on a bill while it is disputed</Checkbox>
        <Checkbox checked={rules.holdDisconnection} onChange={(e) => setDraft({ ...rules, holdDisconnection: e.target.checked })}>Don't list a consumer for disconnection over a disputed bill</Checkbox>
      </div>
      <PermissionGate permission="waterworks:Location Settings:Edit">
        <Button className="mt-3" type="primary" disabled={!draft} loading={save.isPending} onClick={async () => { await save.mutateAsync(rules); setDraft(null); }}>Save</Button>
      </PermissionGate>
    </Card>
  );
}

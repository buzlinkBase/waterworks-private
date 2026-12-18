import { useState } from "react";
import { Alert, Card, Form, InputNumber, Spin, Typography } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useApprovalRules, useSaveApprovalRules } from "../hooks/use-approval-queries";
import type { ApprovalRules } from "../models/approval.model";

export default function ApprovalRulesPage() {
  const { data, isLoading } = useApprovalRules();
  if (isLoading || !data) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  return <RulesForm initial={data} />;
}

function RulesForm({ initial }: { initial: ApprovalRules }) {
  const currency = useCurrency();
  const save = useSaveApprovalRules();
  const [rules, setRules] = useState(initial);
  return (
    <>
      <PageHeader title="Approval rules" subtitle="When a request needs more than one approval, and how long it may wait." />
      <Card className="max-w-2xl">
        <Form layout="vertical">
          <Form.Item label="Memos of this amount or more need a second approval" extra="0 means one approval is always enough.">
            <InputNumber className="w-full" min={0} precision={2} value={rules.secondApprovalAmount} onChange={(v) => setRules({ ...rules, secondApprovalAmount: v ?? 0 })} />
          </Form.Item>
          <Form.Item label="A request is overdue after (hours)" extra="Overdue requests are marked and listed first in the approvals inbox.">
            <InputNumber className="w-full" min={1} max={720} precision={0} value={rules.reminderHours} onChange={(v) => setRules({ ...rules, reminderHours: v ?? 48 })} />
          </Form.Item>
          <Alert className="mb-4" type="info" showIcon message={rules.secondApprovalAmount > 0
            ? `A credit or debit memo of ${formatMoney(rules.secondApprovalAmount, currency)} or more is approved twice, by two different people, and the second must be allowed to approve large amounts.`
            : "Every memo needs one approval, by someone other than the person who asked."} />
          <PermissionGate permission="waterworks:Location Settings:Edit">
            <Button type="primary" loading={save.isPending} onClick={() => save.mutate(rules)}>Save</Button>
          </PermissionGate>
          {save.isSuccess && <Typography.Text type="success" className="ml-3">Saved</Typography.Text>}
        </Form>
      </Card>
    </>
  );
}

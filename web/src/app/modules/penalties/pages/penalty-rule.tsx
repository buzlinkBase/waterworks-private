import { useState } from "react";
import { Alert, Card, Form, InputNumber, Radio, Spin, Switch, Typography } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { usePenaltyRule, useSavePenaltyRule } from "../hooks/use-penalty-queries";
import type { PenaltyRule } from "../models/penalty.model";

export default function PenaltyRulePage() {
  const { data, isLoading } = usePenaltyRule();
  if (isLoading || !data) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  return <RuleForm initial={data} />;
}

/** What the rule means for a 378.00 bill left unpaid, in words, so the manager can check it says what they intend. */
function describe(rule: PenaltyRule, currency: string): string {
  if (!rule.isEnabled) return "Late payments are not penalised.";
  const amount = rule.method === "Percent" ? `${rule.value}% of what is unpaid` : `${formatMoney(rule.value, currency)}`;
  const when = rule.graceDays === 0 ? "after its penalty date" : `${rule.graceDays} day${rule.graceDays === 1 ? "" : "s"} after its penalty date`;
  const often = rule.recurrence === "Once" ? "once" : "again with every bill run";
  const cap = rule.capPercent ? `, at most ${rule.capPercent}% of the bill in all` : "";
  return `A bill still unpaid ${when} is charged ${amount}, ${often}${cap}. It is added to the consumer's next bill.`;
}

function RuleForm({ initial }: { initial: PenaltyRule }) {
  const currency = useCurrency();
  const save = useSavePenaltyRule();
  const [rule, setRule] = useState<PenaltyRule>(initial);
  const set = <K extends keyof PenaltyRule>(key: K, value: PenaltyRule[K]) => setRule((r) => ({ ...r, [key]: value }));
  const valid = !rule.isEnabled || rule.value > 0;

  return (
    <>
      <PageHeader title="Penalties" subtitle="The late-payment rule of this location. A bill left unpaid past its penalty date is charged on the consumer's next bill." />
      <Card className="max-w-2xl">
        <Form layout="vertical">
          <Form.Item label="Charge late-payment penalties"><Switch checked={rule.isEnabled} onChange={(v) => set("isEnabled", v)} /></Form.Item>
          <fieldset disabled={!rule.isEnabled} className="m-0 border-0 p-0">
            <Form.Item label="The penalty is">
              <Radio.Group optionType="button" value={rule.method} onChange={(e) => set("method", e.target.value)}
                options={[{ value: "Percent", label: "A percentage of what is unpaid" }, { value: "Flat", label: "A fixed amount" }]} />
            </Form.Item>
            <div className="grid gap-3 sm:grid-cols-3">
              <Form.Item label={rule.method === "Percent" ? "Percent" : "Amount"}><InputNumber className="w-full" min={0} max={rule.method === "Percent" ? 100 : undefined} precision={2} value={rule.value} onChange={(v) => set("value", v ?? 0)} /></Form.Item>
              <Form.Item label="Grace days" extra="After the penalty date."><InputNumber className="w-full" min={0} max={365} precision={0} value={rule.graceDays} onChange={(v) => set("graceDays", v ?? 0)} /></Form.Item>
              <Form.Item label="Cap (% of the bill)" extra="Empty: no cap."><InputNumber className="w-full" min={0} max={1000} precision={2} value={rule.capPercent} onChange={(v) => set("capPercent", v)} /></Form.Item>
            </div>
            <Form.Item label="How often">
              <Radio.Group optionType="button" value={rule.recurrence} onChange={(e) => set("recurrence", e.target.value)}
                options={[{ value: "Once", label: "Once for each overdue bill" }, { value: "EveryBill", label: "Again with every bill run" }]} />
            </Form.Item>
          </fieldset>
          <Alert className="mb-4" type="info" showIcon message={describe(rule, currency)} />
          <PermissionGate permission="waterworks:Location Settings:Edit">
            <Button type="primary" disabled={!valid} loading={save.isPending} onClick={() => save.mutate(rule)}>Save</Button>
          </PermissionGate>
          {save.isSuccess && <Typography.Text type="success" className="ml-3">Saved</Typography.Text>}
          <Typography.Paragraph type="secondary" className="mb-0 mt-4">
            Penalties are worked out when the bills are made, from what the ledger shows unpaid then, and become final when the bills are posted. A consumer can be exempted on their own page.
          </Typography.Paragraph>
        </Form>
      </Card>
    </>
  );
}

import { useState } from "react";
import { Card, Form, Radio, Switch } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { useCatchUpRules, useSaveCatchUpRules } from "@/app/modules/billing/hooks/use-billing-queries";
import type { CatchUpRules } from "@/app/modules/billing/models/billing.model";
import { SETTINGS_EDIT } from "../models/settings.model";

/** What happens to a month a consumer was not billed for. */
export function CatchUpSettings() {
  const { data } = useCatchUpRules();
  const save = useSaveCatchUpRules();
  const canEdit = useHasPermission(SETTINGS_EDIT);
  const [draft, setDraft] = useState<CatchUpRules | null>(null);
  const rules = draft ?? data;
  if (!rules) return <Card size="small" title="When a consumer was not billed for a month" loading />;
  return (
    <Form layout="vertical" disabled={!canEdit}>
      <Card size="small" title="When a consumer was not billed for a month">
        <Form.Item label="Add it to the next bill" tooltip="For months that were read or flat rate. Off: that month is charged only if staff make its bill or add a debit memo.">
          <Switch checked={rules.enabled} onChange={(enabled) => setDraft({ ...rules, enabled })} />
        </Form.Item>
        <Form.Item label="How a bill for several months is priced" extra="Also used when the meter was not read: the next reading then holds the water of both months.">
          <Radio.Group value={rules.pricing} onChange={(e) => setDraft({ ...rules, pricing: e.target.value as CatchUpRules["pricing"] })}>
            <div className="flex flex-col gap-2">
              <Radio value="ByMonth">Each month on its own, as if billed on time</Radio>
              <Radio value="Together">All the water as one month (one minimum charge, but it can reach a higher rate)</Radio>
            </div>
          </Radio.Group>
        </Form.Item>
      </Card>
      {canEdit && <Button className="mt-4" type="primary" disabled={!draft} loading={save.isPending} onClick={async () => { await save.mutateAsync(rules); setDraft(null); }}>Save</Button>}
    </Form>
  );
}

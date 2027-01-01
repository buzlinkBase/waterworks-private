import { useState } from "react";
import { Card, Form, Input, InputNumber } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { useRules, useSaveRules } from "@/app/modules/disconnections/hooks/use-disconnection-queries";
import type { Rules } from "@/app/modules/disconnections/models/disconnection.model";
import { SETTINGS_EDIT } from "../models/settings.model";

/** Who may be listed for disconnection, when they may be cut, and what coming back costs. */
export function DisconnectionSettings() {
  const { data } = useRules();
  const save = useSaveRules();
  const canEdit = useHasPermission(SETTINGS_EDIT);
  const [draft, setDraft] = useState<Rules | null>(null);
  const rules = draft ?? data;
  if (!rules) return <Card size="small" title="Disconnecting for unpaid bills" loading />;
  return (
    <Form layout="vertical" disabled={!canEdit}>
      <div className="flex flex-col gap-4">
        <Card size="small" title="Disconnecting for unpaid bills">
          <div className="form-grid-2">
            <Form.Item label="Smallest overdue amount" tooltip="A consumer is listed only when at least this much is overdue: posted bills past their disconnection date and still unpaid.">
              <InputNumber className="w-full!" min={0} precision={2} value={rules.minAmount} onChange={(v) => setDraft({ ...rules, minAmount: v ?? 0 })} />
            </Form.Item>
            <Form.Item label="Notice period (days)" tooltip="Days after the disconnection date before service may be cut. The disconnection date is set per zone in the billing period.">
              <InputNumber className="w-full!" min={0} max={60} precision={0} value={rules.noticeDays} onChange={(v) => setDraft({ ...rules, noticeDays: v ?? 0 })} />
            </Form.Item>
            <Form.Item label="Longest promise to pay (days)" tooltip="How many days ahead a consumer can promise to pay, from 1 to 90. They are not listed for disconnection until the day promised has passed.">
              <InputNumber className="w-full!" min={1} max={90} precision={0} value={rules.promiseDays} onChange={(v) => setDraft({ ...rules, promiseDays: v ?? 30 })} />
            </Form.Item>
            <Form.Item label="No-disconnect days" tooltip="Days of the week or dates when nobody is cut, separated by commas.">
              <Input placeholder="Sat, Sun, 2026-12-25" value={rules.noDisconnectDays ?? ""} onChange={(e) => setDraft({ ...rules, noDisconnectDays: e.target.value || null })} />
            </Form.Item>
          </div>
        </Card>
        <Card size="small" title="Reconnection">
          <div className="form-grid-2">
            <Form.Item label="Reconnection fee" tooltip="Charged when the reconnection is requested. Leave it at 0 for no fee.">
              <InputNumber className="w-full!" min={0} precision={2} value={rules.reconnectionFee} onChange={(v) => setDraft({ ...rules, reconnectionFee: v ?? 0 })} />
            </Form.Item>
          </div>
        </Card>
      </div>
      {canEdit && <Button className="mt-4" type="primary" disabled={!draft} loading={save.isPending} onClick={async () => { await save.mutateAsync(rules); setDraft(null); }}>Save</Button>}
    </Form>
  );
}

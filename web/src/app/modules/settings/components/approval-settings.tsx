import { useState } from "react";
import { Card, Form, InputNumber, Switch } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { useApprovalRules, useSaveApprovalRules } from "@/app/modules/approvals/hooks/use-approval-queries";
import type { ApprovalRules } from "@/app/modules/approvals/models/approval.model";
import { SETTINGS_EDIT } from "../models/settings.model";

/** What applies to every approval, whatever its workflow. */
export function ApprovalSettings() {
  const { data } = useApprovalRules();
  const save = useSaveApprovalRules();
  const canEdit = useHasPermission(SETTINGS_EDIT);
  const [draft, setDraft] = useState<ApprovalRules | null>(null);
  const rules = draft ?? data;
  if (!rules) return <Card size="small" title="Approvals" loading />;
  return (
    <Form layout="vertical" disabled={!canEdit}>
      <Card size="small" title="Approvals">
        <div className="form-grid-2">
          <Form.Item label="Let Owners and Admins decide any approval step"
            tooltip="When on, an Owner or Admin who may approve that kind of request can approve or reject any step, even if they aren't an approver on it and even their own request. The decision completes the step.">
            <Switch checked={rules.ownerAdminOverride} onChange={(v) => setDraft({ ...rules, ownerAdminOverride: v })} />
          </Form.Item>
          <Form.Item label="A request is overdue after (hours)" tooltip="Overdue requests are marked and listed first in the approvals inbox.">
            <InputNumber className="w-full!" min={1} max={720} precision={0} value={rules.reminderHours} onChange={(v) => setDraft({ ...rules, reminderHours: v ?? 48 })} />
          </Form.Item>
        </div>
      </Card>
      {canEdit && <Button className="mt-4" type="primary" disabled={!draft} loading={save.isPending} onClick={async () => { await save.mutateAsync(rules); setDraft(null); }}>Save</Button>}
    </Form>
  );
}

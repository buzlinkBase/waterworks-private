import { useState } from "react";
import { Card, Form, Switch } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { useDisputeRules, useSaveDisputeRules, type DisputeRules } from "@/app/modules/disputes/dispute.api";
import { SETTINGS_EDIT } from "../models/settings.model";

/** What an open bill dispute holds. */
export function DisputeSettings() {
  const { data } = useDisputeRules();
  const save = useSaveDisputeRules();
  const canEdit = useHasPermission(SETTINGS_EDIT);
  const [draft, setDraft] = useState<DisputeRules | null>(null);
  const rules = draft ?? data;
  if (!rules) return <Card size="small" title="While a bill is disputed" loading />;
  return (
    <Form layout="vertical" disabled={!canEdit}>
      <Card size="small" title="While a bill is disputed">
        <div className="form-grid-2">
          <Form.Item label="Hold the late-payment penalty" tooltip="No late-payment penalty is charged on the disputed bill until the dispute is closed.">
            <Switch checked={rules.holdPenalty} onChange={(v) => setDraft({ ...rules, holdPenalty: v })} />
          </Form.Item>
          <Form.Item label="Hold the disconnection" tooltip="The consumer is not listed for disconnection over the disputed bill until the dispute is closed.">
            <Switch checked={rules.holdDisconnection} onChange={(v) => setDraft({ ...rules, holdDisconnection: v })} />
          </Form.Item>
        </div>
      </Card>
      {canEdit && <Button className="mt-4" type="primary" disabled={!draft} loading={save.isPending} onClick={async () => { await save.mutateAsync(rules); setDraft(null); }}>Save</Button>}
    </Form>
  );
}

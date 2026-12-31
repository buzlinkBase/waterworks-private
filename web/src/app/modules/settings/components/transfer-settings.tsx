import { useState } from "react";
import { Card, Form, InputNumber, Radio, Select, Switch } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { useSaveTransferRules, useTransferRules } from "@/app/modules/transfers/hooks/use-transfer-queries";
import type { TransferRules, TransferStep, UnpaidRule } from "@/app/modules/transfers/models/transfer.model";
import { SETTINGS_EDIT } from "../models/settings.model";

const STEP_OPTIONS: { value: TransferStep; label: string }[] = [
  { value: "Always", label: "Every transfer" }, { value: "NewSiteOnly", label: "Only to a new address" }, { value: "Never", label: "Never" },
];
const UNPAID_OPTIONS: { value: UnpaidRule; label: string }[] = [
  { value: "Everything", label: "Everything owed" }, { value: "OverdueOnly", label: "Only overdue bills" }, { value: "Nothing", label: "Nothing" },
];

/** How this location moves a connection: the steps, what is paid first, the fees, the meter and the papers. */
export function TransferSettings() {
  const { data } = useTransferRules();
  const save = useSaveTransferRules();
  const canEdit = useHasPermission(SETTINGS_EDIT);
  const [draft, setDraft] = useState<TransferRules | null>(null);
  const rules = draft ?? data;
  if (!rules) return <Card size="small" title="Moving a connection" loading />;
  const set = (part: Partial<TransferRules>) => setDraft({ ...rules, ...part });
  return (
    <Form layout="vertical" disabled={!canEdit}>
      <div className="flex flex-col gap-4">
        <Card size="small" title="Steps">
          <Form.Item label="Inspect the new place"><Radio.Group value={rules.inspection} onChange={(e) => set({ inspection: e.target.value as TransferStep })} options={STEP_OPTIONS} /></Form.Item>
          <Form.Item label="Approval" tooltip="A request to move with a balance unpaid is always approved, whatever is chosen here."><Radio.Group value={rules.approval} onChange={(e) => set({ approval: e.target.value as TransferStep })} options={STEP_OPTIONS} /></Form.Item>
          <Form.Item label="Disconnected consumers may also be moved" tooltip="They stay disconnected at the new place until they are reconnected."><Switch checked={rules.allowDisconnected} onChange={(allowDisconnected) => set({ allowDisconnected })} /></Form.Item>
        </Card>
        <Card size="small" title="Payment">
          <Form.Item label="What must be paid before the move"><Radio.Group value={rules.unpaid} onChange={(e) => set({ unpaid: e.target.value as UnpaidRule })} options={UNPAID_OPTIONS} /></Form.Item>
          {rules.unpaid !== "Nothing" && (
            <Form.Item label="Allow exceptions, with approval" tooltip="Staff can ask to move a consumer who still owes. They give a reason and someone else approves it."><Switch checked={rules.allowException} onChange={(allowException) => set({ allowException })} /></Form.Item>
          )}
          <Form.Item label="The transfer's own charges are paid before the move" tooltip="Off: they stay on the account and are collected later."><Switch checked={rules.payChargesFirst} onChange={(payChargesFirst) => set({ payChargesFirst })} /></Form.Item>
          <div className="form-grid-2">
            <Form.Item label="Fee to move to a new address" tooltip="Charged once the transfer is approved. Leave it at 0 for no fee."><InputNumber className="w-full!" min={0} precision={2} value={rules.transferFee} onChange={(v) => set({ transferFee: v ?? 0 })} /></Form.Item>
            <Form.Item label="Fee to move on the same property" tooltip="Charged once the transfer is approved. Leave it at 0 for no fee."><InputNumber className="w-full!" min={0} precision={2} value={rules.relocationFee} onChange={(v) => set({ relocationFee: v ?? 0 })} /></Form.Item>
          </div>
        </Card>
        <Card size="small" title="Meter">
          <Form.Item label="Charge the old place's usage on the day of the move" tooltip="Off: when the same meter moves, the next bill covers the whole month. When another meter is fitted, the old meter's usage is always charged at the move.">
            <Switch checked={rules.chargeUsageAtMove} onChange={(chargeUsageAtMove) => set({ chargeUsageAtMove })} />
          </Form.Item>
        </Card>
        <Card size="small" title="Documents">
          <Form.Item label="Documents to ask for" extra="Type one and press Enter.">
            <Select mode="tags" open={false} suffixIcon={null} value={rules.documents} onChange={(documents: string[]) => set({ documents, documentsRequired: rules.documentsRequired && documents.length > 0 })} />
          </Form.Item>
          <Form.Item label="All must be on file before the transfer is approved"><Switch disabled={!canEdit || rules.documents.length === 0} checked={rules.documentsRequired} onChange={(documentsRequired) => set({ documentsRequired })} /></Form.Item>
        </Card>
      </div>
      {canEdit && <Button className="mt-4" type="primary" disabled={!draft} loading={save.isPending} onClick={async () => { await save.mutateAsync(rules); setDraft(null); }}>Save</Button>}
    </Form>
  );
}

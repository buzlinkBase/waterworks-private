import { useState } from "react";
import { Card, Checkbox, Form, InputNumber, Select, Switch } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { useMaintenanceRules, useSaveMaintenanceRules } from "@/app/modules/maintenance/hooks/use-maintenance-queries";
import type { MaintenanceRules } from "@/app/modules/maintenance/models/maintenance.model";
import { SETTINGS_EDIT } from "../models/settings.model";

/** How this location does its repairs: what needs approval, how the work is checked, and how deadlines count. */
export function MaintenanceSettings() {
  const { data } = useMaintenanceRules();
  const save = useSaveMaintenanceRules();
  const canEdit = useHasPermission(SETTINGS_EDIT);
  const [draft, setDraft] = useState<MaintenanceRules | null>(null);
  const rules = draft ?? data;
  if (!rules) return <Card size="small" title="Repairs" loading />;
  const set = (part: Partial<MaintenanceRules>) => setDraft({ ...rules, ...part });
  return (
    <Form layout="vertical" disabled={!canEdit}>
      <div className="flex flex-col gap-4">
        <Card size="small" title="Approval">
          <Form.Item><Checkbox checked={rules.approvalFrom !== null} onChange={(e) => set({ approvalFrom: e.target.checked ? 5000 : null })}>Job orders need approval from a certain cost</Checkbox></Form.Item>
          {rules.approvalFrom !== null && (
            <>
              <Form.Item label="From an estimate of" extra="0: every job order. Scheduled care never needs it."><InputNumber className="w-60!" min={0} precision={2} value={rules.approvalFrom} onChange={(v) => set({ approvalFrom: v ?? 0 })} /></Form.Item>
              <Form.Item label="Emergencies may start before approval" tooltip="They are listed in a report of their own."><Switch checked={rules.emergencyFirst} onChange={(emergencyFirst) => set({ emergencyFirst })} /></Form.Item>
            </>
          )}
        </Card>
        <Card size="small" title="Work">
          <Form.Item label="The whole checklist must be ticked before the work is done"><Switch checked={rules.checklistRequired} onChange={(checklistRequired) => set({ checklistRequired })} /></Form.Item>
          <Form.Item label="Someone else checks the work" tooltip="Whoever recorded the work as done can't be the one to check it."><Switch checked={rules.separateVerifier} onChange={(separateVerifier) => set({ separateVerifier })} /></Form.Item>
          <Form.Item label="Causes to choose from" extra="Type one and press Enter. The crew may also type another."><Select mode="tags" open={false} suffixIcon={null} value={rules.causes} onChange={(causes: string[]) => set({ causes })} /></Form.Item>
        </Card>
        <Card size="small" title="Water lost">
          <Form.Item label="Cost to produce 1 m³" extra="Values the water a leak lost, on the job, its printed report and the leak report. Empty: shown in m³ only."><InputNumber className="w-60!" min={0} precision={2} value={rules.waterCost} onChange={(waterCost) => set({ waterCost })} /></Form.Item>
        </Card>
        <Card size="small" title="Deadlines" extra="The hours are set per problem type, in Master data.">
          <Form.Item label="Time on hold doesn't count" tooltip="The time to finish moves by as long as the job was on hold."><Switch checked={rules.holdPauses} onChange={(holdPauses) => set({ holdPauses })} /></Form.Item>
          <Form.Item label="Mark a job nearly late"><InputNumber className="w-60!" min={0} max={720} precision={0} suffix="hours before" value={rules.soonHours} onChange={(v) => set({ soonHours: v ?? 0 })} /></Form.Item>
        </Card>
        <Card size="small" title="Same problem again">
          <div className="form-grid-2">
            <Form.Item label="Reports are shown as maybe the same within" extra="Also how near a repeat repair is."><InputNumber className="w-full!" min={0} max={5000} precision={0} suffix="meters" value={rules.nearbyMeters} onChange={(v) => set({ nearbyMeters: v ?? 0 })} /></Form.Item>
            <Form.Item label="A repair counts as a repeat within"><InputNumber className="w-full!" min={1} max={730} precision={0} suffix="days" value={rules.repeatDays} onChange={(v) => set({ repeatDays: v ?? 1 })} /></Form.Item>
          </div>
        </Card>
      </div>
      {canEdit && <Button className="mt-4" type="primary" disabled={!draft || rules.causes.length === 0} loading={save.isPending} onClick={async () => { await save.mutateAsync(rules); setDraft(null); }}>Save</Button>}
    </Form>
  );
}

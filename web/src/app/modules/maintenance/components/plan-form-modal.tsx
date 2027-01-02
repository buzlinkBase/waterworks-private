import { useEffect, useState } from "react";
import { DatePicker, Form, Input, InputNumber, Modal, Radio, Select, Switch } from "antd";
import dayjs from "dayjs";
import { AddZone } from "@/app/modules/structure/components/add-config";
import { WithAdd } from "@/shared/components/with-add";
import { choices, UNIT_LABEL } from "../constants/label.const";
import { useAssetChoices, useCrewChoices, useProblemTypeChoices, useZoneChoices } from "../hooks/use-choices";
import { useProblemTypes, useSavePlan } from "../hooks/use-maintenance-queries";
import type { Plan, PlanRequest } from "../models/maintenance.model";
import { checklistOf } from "../utils/job-rules";
import { AddAsset, AddCrew, AddProblemType } from "./add-maintenance";

type Draft = Omit<PlanRequest, "problemTypeId" | "checklist" | "nextDueOn"> & { problemTypeId: string | null; checklist: string | null; nextDueOn: string | null };
const BLANK: Draft = { name: "", description: null, problemTypeId: null, assetId: null, zoneId: null, crewId: null, every: 1, unit: "Months", fromCompletion: false, nextDueOn: null, leadDays: 3, checklist: null, estimatedCost: 0, isActive: true };

/** Care that comes back. Each time it is due a job order is made by itself. */
export function PlanFormModal({ open, editing, onClose }: { open: boolean; editing: Plan | null; onClose: () => void }) {
  const save = useSavePlan();
  const [draft, setDraft] = useState<Draft>(BLANK);
  const set = (part: Partial<Draft>) => setDraft((d) => ({ ...d, ...part }));
  const { data: types } = useProblemTypes();
  const typeChoices = useProblemTypeChoices(draft.problemTypeId);
  const assets = useAssetChoices(draft.assetId);
  const crews = useCrewChoices(draft.crewId);
  const zones = useZoneChoices();
  useEffect(() => {
    if (open) setDraft(editing ? {
      name: editing.name, description: editing.description, problemTypeId: editing.problemTypeId, assetId: editing.assetId, zoneId: editing.zoneId, crewId: editing.crewId, every: editing.every, unit: editing.unit, fromCompletion: editing.fromCompletion,
      nextDueOn: editing.nextDueOn, leadDays: editing.leadDays, checklist: editing.checklist.join("\n"), estimatedCost: editing.estimatedCost, isActive: editing.isActive,
    } : BLANK);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);
  const checklist = draft.checklist ?? types?.find((t) => t.id === draft.problemTypeId)?.checklist.join("\n") ?? "";
  const ready = !!draft.name.trim() && !!draft.problemTypeId && (!!draft.assetId || !!draft.zoneId) && !!draft.nextDueOn;
  return (
    <Modal open={open} title={editing ? `Edit ${editing.name}` : "Add a schedule"} okText="Save" width={640} maskClosable={false} onCancel={onClose} okButtonProps={{ disabled: !ready, loading: save.isPending }}
      onOk={async () => {
        await save.mutateAsync({ id: editing?.id ?? null, body: { ...draft, name: draft.name.trim(), description: draft.description?.trim() || null, problemTypeId: draft.problemTypeId!, nextDueOn: draft.nextDueOn!, checklist: checklistOf(checklist) } });
        onClose();
      }}>
      <Form layout="vertical">
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label="Name" required><Input maxLength={200} placeholder="Monthly flushing, Zone 2" value={draft.name} onChange={(e) => set({ name: e.target.value })} /></Form.Item>
          <Form.Item label="Type of work" required><WithAdd add={<AddProblemType onCreated={(problemTypeId) => set({ problemTypeId })} />}><Select showSearch optionFilterProp="label" value={draft.problemTypeId ?? undefined} onChange={(v: string) => set({ problemTypeId: v })} options={typeChoices} /></WithAdd></Form.Item>
          <Form.Item label="Asset" extra="Choose the asset, or the zone it is for."><WithAdd add={<AddAsset onCreated={(assetId) => set({ assetId })} />}><Select allowClear showSearch optionFilterProp="label" value={draft.assetId ?? undefined} onChange={(v) => set({ assetId: v ?? null })} options={assets} /></WithAdd></Form.Item>
          <Form.Item label="Zone"><WithAdd add={<AddZone onCreated={(zoneId) => set({ zoneId })} />}><Select allowClear showSearch optionFilterProp="label" value={draft.zoneId ?? undefined} onChange={(v) => set({ zoneId: v ?? null })} options={zones.options} /></WithAdd></Form.Item>
          <Form.Item label="Comes back every">
            <div className="flex gap-2">
              <InputNumber className="w-24!" aria-label="How many" min={1} max={365} precision={0} value={draft.every} onChange={(v) => set({ every: v ?? 1 })} />
              <Select className="flex-1" aria-label="Days, weeks or months" value={draft.unit} onChange={(unit) => set({ unit })} options={choices(UNIT_LABEL)} />
            </div>
          </Form.Item>
          <Form.Item label="Next due" required><DatePicker className="w-full" format="MMM D, YYYY" value={draft.nextDueOn ? dayjs(draft.nextDueOn) : null} onChange={(d) => set({ nextDueOn: d?.format("YYYY-MM-DD") ?? null })} /></Form.Item>
        </div>
        <Form.Item label="The next date counts from">
          <Radio.Group value={draft.fromCompletion} onChange={(e) => set({ fromCompletion: e.target.value as boolean })} options={[{ value: false, label: "The day it was due" }, { value: true, label: "The day it was done" }]} />
        </Form.Item>
        <div className="grid gap-x-3 sm:grid-cols-3">
          <Form.Item label="Make the job" extra="Days before it is due."><InputNumber className="w-full!" min={0} max={90} precision={0} suffix="days ahead" value={draft.leadDays} onChange={(v) => set({ leadDays: v ?? 0 })} /></Form.Item>
          <Form.Item label="Crew"><WithAdd add={<AddCrew onCreated={(crewId) => set({ crewId })} />}><Select allowClear showSearch optionFilterProp="label" placeholder="Assign later" value={draft.crewId ?? undefined} onChange={(v) => set({ crewId: v ?? null })} options={crews} /></WithAdd></Form.Item>
          <Form.Item label="Estimated cost"><InputNumber className="w-full!" min={0} precision={2} value={draft.estimatedCost} onChange={(v) => set({ estimatedCost: v ?? 0 })} /></Form.Item>
        </div>
        <Form.Item label="What has to be done" extra="The name, if empty."><Input.TextArea rows={2} maxLength={1000} value={draft.description ?? ""} onChange={(e) => set({ description: e.target.value })} /></Form.Item>
        <Form.Item label="Checklist" extra="One line each."><Input.TextArea autoSize={{ minRows: 2, maxRows: 8 }} value={checklist} onChange={(e) => set({ checklist: e.target.value })} /></Form.Item>
        {editing && <Form.Item label="Active" extra="Off: no more jobs are made."><Switch checked={draft.isActive} onChange={(isActive) => set({ isActive })} /></Form.Item>}
      </Form>
    </Modal>
  );
}

import { useEffect, useState } from "react";
import { Checkbox, DatePicker, Form, Input, InputNumber, Modal, Radio, Select } from "antd";
import dayjs from "dayjs";
import { AddZone } from "@/app/modules/structure/components/add-config";
import { WithAdd } from "@/shared/components/with-add";
import { useZoneChoices } from "../hooks/use-choices";
import { useInterruptionReach, useSaveInterruption } from "../hooks/use-maintenance-queries";
import { emailNote } from "../utils/interruption-email";
import type { Interruption, InterruptionKind, JobOrder } from "../models/maintenance.model";

interface Props {
  open: boolean;
  editing?: Interruption | null;
  /** The repair that needs the water off. */
  job?: JobOrder | null;
  onClose: () => void;
  onSaved?: (saved: Interruption) => void;
}
interface Draft { kind: InterruptionKind; reason: string; zoneIds: string[]; range: [dayjs.Dayjs, dayjs.Dayjs] | null; areas: string; advice: string; consumers: number | null; notes: string; email: boolean }
const BLANK: Draft = { kind: "Planned", reason: "", zoneIds: [], range: null, areas: "", advice: "", consumers: null, notes: "", email: true };

/** Announce that the water goes off: when, where and why. The notice to post is printed from it. */
export function InterruptionModal({ open, editing, job, onClose, onSaved }: Props) {
  const save = useSaveInterruption();
  const zones = useZoneChoices();
  const [draft, setDraft] = useState<Draft>(BLANK);
  const set = (part: Partial<Draft>) => setDraft((d) => ({ ...d, ...part }));
  useEffect(() => {
    if (!open) return;
    setDraft(editing ? {
      kind: editing.kind, reason: editing.reason, zoneIds: editing.zones.map((z) => z.id), range: [dayjs(editing.startsAt), dayjs(editing.expectedEndAt)], areas: editing.areas ?? "", advice: editing.advice ?? "", consumers: editing.consumersAffected, notes: editing.notes ?? "", email: editing.emailConsumers,
    } : { ...BLANK, kind: job?.priority === "Emergency" ? "Emergency" : "Planned", reason: job ? `${job.problemType}: ${job.description}`.slice(0, 300) : "", zoneIds: job?.zoneId ? [job.zoneId] : [], areas: job?.address ?? "" });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);
  const { data: reach, isLoading } = useInterruptionReach(draft.zoneIds, open);
  const over = !!draft.range && !draft.range[1].isAfter(dayjs());
  // One emailed before stays so; without a mail server nothing new can be.
  const canEmail = !over && (!!reach?.canSend || !!editing?.emailConsumers);
  // Zones that can't be listed for this person still show what was chosen.
  const options = [...zones.options, ...(editing?.zones ?? []).filter((z) => !zones.options.some((o) => o.value === z.id)).map((z) => ({ value: z.id, label: `${z.name} · ${z.barangay}` }))];
  const ready = !!draft.reason.trim() && draft.zoneIds.length > 0 && !!draft.range && draft.range[1].isAfter(draft.range[0]);
  return (
    <Modal open={open} title={editing ? `Change ${editing.interruptionNumber}` : "Announce a water interruption"} okText="Save" width={640} maskClosable={false} onCancel={onClose} okButtonProps={{ disabled: !ready || (draft.zoneIds.length > 0 && isLoading), loading: save.isPending }}
      onOk={async () => {
        const saved = await save.mutateAsync({ id: editing?.id ?? null, body: {
          kind: draft.kind, reason: draft.reason.trim(), zoneIds: draft.zoneIds, startsAt: draft.range![0].toISOString(), expectedEndAt: draft.range![1].toISOString(), areas: draft.areas.trim() || null, advice: draft.advice.trim() || null,
          jobOrderId: editing ? editing.jobOrderId : (job?.id ?? null), consumersAffected: draft.consumers, notes: draft.notes.trim() || null,
          emailConsumers: canEmail ? draft.email : !!editing?.emailConsumers && draft.email,
        } });
        onSaved?.(saved);
        onClose();
      }}>
      <Form layout="vertical">
        <Form.Item label="Kind"><Radio.Group optionType="button" value={draft.kind} onChange={(e) => set({ kind: e.target.value as InterruptionKind })} options={[{ value: "Planned", label: "Planned" }, { value: "Emergency", label: "Emergency" }]} /></Form.Item>
        <Form.Item label="Reason" required><Input maxLength={300} placeholder="Repair of the main line along Rizal St." value={draft.reason} onChange={(e) => set({ reason: e.target.value })} /></Form.Item>
        <Form.Item label="Zones without water" required><WithAdd add={<AddZone onCreated={(id) => setDraft((d) => ({ ...d, zoneIds: [...d.zoneIds, id] }))} />}><Select mode="multiple" optionFilterProp="label" value={draft.zoneIds} onChange={(zoneIds: string[]) => set({ zoneIds })} options={options} /></WithAdd></Form.Item>
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label="Water goes off" required><DatePicker className="w-full" showTime={{ format: "HH:mm" }} format="MMM D, YYYY h:mm A" value={draft.range?.[0] ?? null} onChange={(v) => set({ range: v ? [v, draft.range?.[1].isAfter(v) ? draft.range[1] : v.add(4, "hour")] : null })} /></Form.Item>
          <Form.Item label="Expected back" required validateStatus={draft.range && !draft.range[1].isAfter(draft.range[0]) ? "error" : undefined} help={draft.range && !draft.range[1].isAfter(draft.range[0]) ? "Must be after the water goes off" : undefined}>
            <DatePicker className="w-full" showTime={{ format: "HH:mm" }} format="MMM D, YYYY h:mm A" disabled={!draft.range} value={draft.range?.[1] ?? null} onChange={(v) => v && draft.range && set({ range: [draft.range[0], v] })} />
          </Form.Item>
        </div>
        <Form.Item label="Streets or areas" extra="On the notice and in the email."><Input.TextArea rows={2} maxLength={1000} value={draft.areas} onChange={(e) => set({ areas: e.target.value })} /></Form.Item>
        <Form.Item label="Advice to consumers"><Input.TextArea rows={2} maxLength={1000} placeholder="Please store enough water. Let the tap run until it is clear when the water is back." value={draft.advice} onChange={(e) => set({ advice: e.target.value })} /></Form.Item>
        <Form.Item extra={emailNote(reach, { zones: draft.zoneIds.length, over, before: editing?.emailConsumers ?? false })}>
          <Checkbox checked={canEmail && draft.email} disabled={!canEmail} onChange={(e) => set({ email: e.target.checked })}>Email the consumers in these zones</Checkbox>
        </Form.Item>
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label="Consumers affected" extra="Every active consumer of the zones, if empty."><InputNumber className="w-full!" min={0} precision={0} value={draft.consumers} onChange={(consumers) => set({ consumers })} /></Form.Item>
          <Form.Item label="Note" extra="For the office only."><Input maxLength={500} value={draft.notes} onChange={(e) => set({ notes: e.target.value })} /></Form.Item>
        </div>
      </Form>
    </Modal>
  );
}

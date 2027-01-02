import { useEffect, useState } from "react";
import { Checkbox, DatePicker, Form, Input, Modal, Select } from "antd";
import dayjs from "dayjs";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { WithAdd } from "@/shared/components/with-add";
import { choices, JOB_KIND_LABEL, PRIORITIES } from "../constants/label.const";
import { JOB_ASSIGN } from "../constants/permission.const";
import { useCrewChoices, useProblemTypeChoices } from "../hooks/use-choices";
import { useProblemTypes, useSaveJob } from "../hooks/use-maintenance-queries";
import type { JobKind, JobOrderDetail, Person, Priority, ServiceRequest } from "../models/maintenance.model";
import { checklistOf, toLines, type LineDraft } from "../utils/job-rules";
import { AddCrew, AddProblemType } from "./add-maintenance";
import { JobLinesEditor } from "./job-lines-editor";
import { PersonSelect } from "./person-select";
import { isSomewhere, NOWHERE, toPlace, WhereFields, whereOf, type Where } from "./where-fields";

interface Props {
  open: boolean;
  /** The job being changed. */
  editing?: JobOrderDetail | null;
  /** The report it is made for: its place, problem and priority are taken over. */
  request?: ServiceRequest | null;
  /** The finished job this one follows up. */
  after?: JobOrderDetail | null;
  onClose: () => void;
  onSaved?: (job: JobOrderDetail) => void;
}

interface Draft {
  problemTypeId: string | null; kind: JobKind; priority: Priority | null; description: string; where: Where; contactName: string; contactNo: string;
  /** Null: the problem type's own. */
  checklist: string | null; isChargeable: boolean; lines: LineDraft[]; crewId: string | null; technician: Person | null; scheduledOn: dayjs.Dayjs | null;
}
const BLANK: Draft = {
  problemTypeId: null, kind: "Corrective", priority: null, description: "", where: NOWHERE, contactName: "", contactNo: "", checklist: null, isChargeable: false, lines: [], crewId: null, technician: null, scheduledOn: null,
};

function startOf({ editing, request, after }: Props): Draft {
  const from = editing?.job ?? after?.job;
  if (from) return {
    ...BLANK, problemTypeId: from.problemTypeId, kind: from.kind, priority: from.priority, where: whereOf(from), contactName: from.contactName ?? "", contactNo: from.contactNo ?? "",
    description: editing ? from.description : "", isChargeable: !!editing && from.isChargeable, checklist: editing ? editing.tasks.map((t) => t.description).join("\n") : null,
  };
  return request ? { ...BLANK, problemTypeId: request.problemTypeId, priority: request.priority, description: request.description, where: whereOf(request), contactName: request.reporterName, contactNo: request.reporterContact ?? "" } : BLANK;
}

/** Plan a job: what and where, the checklist, what it should cost, and who does it. */
export function JobFormModal(props: Props) {
  const { open, editing, request, after, onClose, onSaved } = props;
  const save = useSaveJob();
  const mayAssign = useHasPermission(JOB_ASSIGN);
  const { data: types } = useProblemTypes();
  const [draft, setDraft] = useState<Draft>(BLANK);
  const set = (part: Partial<Draft>) => setDraft((d) => ({ ...d, ...part }));
  const typeChoices = useProblemTypeChoices(draft.problemTypeId);
  const crewChoices = useCrewChoices(draft.crewId, open);
  // eslint-disable-next-line react-hooks/exhaustive-deps
  useEffect(() => { if (open) setDraft(startOf(props)); }, [open]);

  const type = types?.find((t) => t.id === draft.problemTypeId);
  const checklist = draft.checklist ?? type?.checklist.join("\n") ?? "";
  const lines = toLines(draft.lines, false);
  const ready = !!draft.problemTypeId && !!draft.description.trim() && isSomewhere(draft.where) && lines !== null;
  const title = editing ? `Change ${editing.job.jobNumber}` : request ? `Job order for ${request.requestNumber}` : after ? `Follow-up of ${after.job.jobNumber}` : "New job order";
  const known = editing?.job ?? request ?? after?.job;

  return (
    <Modal open={open} title={title} okText={editing ? "Save" : "Make the job order"} width={860} onCancel={onClose} destroyOnHidden maskClosable={false} okButtonProps={{ disabled: !ready, loading: save.isPending }}
      onOk={async () => {
        const saved = await save.mutateAsync({ id: editing?.job.id ?? null, body: {
          problemTypeId: draft.problemTypeId!, kind: draft.kind, priority: draft.priority, description: draft.description.trim(), contactName: draft.contactName.trim() || null, contactNo: draft.contactNo.trim() || null,
          isChargeable: draft.isChargeable && !!draft.where.consumerId, ...toPlace(draft.where), checklist: editing && draft.checklist === editing.tasks.map((t) => t.description).join("\n") ? null : checklistOf(checklist),
          ...(editing ? {} : { lines, crewId: draft.crewId, technicianEmployeeId: draft.technician?.employeeId ?? null, technicianUserId: draft.technician?.userId ?? null, scheduledOn: draft.scheduledOn?.format("YYYY-MM-DD") ?? null, requestIds: request ? [request.id] : [], parentJobId: after?.job.id ?? null }),
        } });
        onSaved?.(saved);
        onClose();
      }}>
      <Form layout="vertical">
        <div className="grid gap-x-3 sm:grid-cols-3">
          <Form.Item label="Problem" required><WithAdd add={<AddProblemType onCreated={(id) => set({ problemTypeId: id, checklist: editing ? draft.checklist : null })} />}><Select showSearch optionFilterProp="label" value={draft.problemTypeId ?? undefined} onChange={(v: string) => set({ problemTypeId: v, checklist: editing ? draft.checklist : null })} options={typeChoices} /></WithAdd></Form.Item>
          <Form.Item label="Kind of job"><Select value={draft.kind} onChange={(v) => set({ kind: v })} options={choices(JOB_KIND_LABEL)} /></Form.Item>
          <Form.Item label="Priority"><Select allowClear placeholder={type ? `Usual: ${type.defaultPriority}` : undefined} value={draft.priority ?? undefined} onChange={(v) => set({ priority: v ?? null })} options={PRIORITIES.map((p) => ({ value: p, label: p }))} /></Form.Item>
        </div>
        <Form.Item label="What has to be done" required><Input.TextArea rows={2} maxLength={1000} value={draft.description} onChange={(e) => set({ description: e.target.value })} /></Form.Item>
        <WhereFields value={draft.where} onChange={(where) => set({ where })} consumerLabel={known?.consumerName ? `${known.accountNo} · ${known.consumerName}` : undefined} />
        {draft.where.consumerId && <Form.Item><Checkbox checked={draft.isChargeable} onChange={(e) => set({ isChargeable: e.target.checked })}>The consumer pays for this repair</Checkbox></Form.Item>}
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label="Contact person"><Input maxLength={200} value={draft.contactName} onChange={(e) => set({ contactName: e.target.value })} /></Form.Item>
          <Form.Item label="Contact number"><Input maxLength={100} value={draft.contactNo} onChange={(e) => set({ contactNo: e.target.value })} /></Form.Item>
        </div>
        <Form.Item label="Checklist" extra="One line each. The crew ticks them while working."><Input.TextArea autoSize={{ minRows: 2, maxRows: 8 }} value={checklist} onChange={(e) => set({ checklist: e.target.value })} /></Form.Item>
        {!editing && (
          <>
            <Form.Item label="Materials, labor and other costs planned" extra="Optional. The estimate decides whether the job needs approval."><JobLinesEditor value={draft.lines} onChange={(l) => set({ lines: l })} crewId={draft.crewId} /></Form.Item>
            {mayAssign && (
              <div className="grid gap-x-3 sm:grid-cols-3">
                <Form.Item label="Crew"><WithAdd add={<AddCrew onCreated={(crewId) => set({ crewId })} />}><Select allowClear showSearch optionFilterProp="label" placeholder="Later" value={draft.crewId ?? undefined} onChange={(v) => set({ crewId: v ?? null })} options={crewChoices} /></WithAdd></Form.Item>
                <Form.Item label="Technician"><PersonSelect placeholder="Later" value={draft.technician} onChange={(technician) => set({ technician })} /></Form.Item>
                <Form.Item label="On"><DatePicker className="w-full" format="MMM D, YYYY" value={draft.scheduledOn} onChange={(v) => set({ scheduledOn: v })} /></Form.Item>
              </div>
            )}
          </>
        )}
      </Form>
    </Modal>
  );
}

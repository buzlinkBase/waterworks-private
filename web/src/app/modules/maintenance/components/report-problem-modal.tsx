import { useEffect, useState } from "react";
import { DatePicker, Form, Input, Modal, Select } from "antd";
import dayjs from "dayjs";
import { WithAdd } from "@/shared/components/with-add";
import { useSettled } from "@/shared/hooks/use-settled";
import { choices, PRIORITIES, SOURCE_LABEL } from "../constants/label.const";
import { useProblemTypeChoices } from "../hooks/use-choices";
import { useProblemTypes, useReportProblem, useSimilarProblems } from "../hooks/use-maintenance-queries";
import type { Priority, RequestSource, ServiceRequest, SimilarQuery } from "../models/maintenance.model";
import { AddProblemType } from "./add-maintenance";
import { SimilarList } from "./similar-list";
import { isSomewhere, NOWHERE, toPlace, WhereFields, whereOf, type Where } from "./where-fields";

/** What is known already, when it is started from a consumer's page or a reading. */
export interface ProblemStart { consumerId?: string; consumerLabel?: string; assetId?: string; source?: RequestSource; description?: string; reporterName?: string; problemCode?: string }

interface Props {
  open: boolean;
  /** The report being corrected. */
  editing?: ServiceRequest | null;
  start?: ProblemStart;
  onClose: () => void;
  onSaved?: (request: ServiceRequest) => void;
}

interface Draft { problemTypeId: string | null; source: RequestSource; priority: Priority | null; description: string; where: Where; reporterName: string; reporterContact: string; reportedAt: dayjs.Dayjs | null }
const BLANK: Draft = { problemTypeId: null, source: "Phone", priority: null, description: "", where: NOWHERE, reporterName: "", reporterContact: "", reportedAt: null };

/** Write down a problem someone reported. Reports and jobs that may be about the same one are shown as the place is filled in. */
export function ReportProblemModal({ open, editing, start, onClose, onSaved }: Props) {
  const save = useReportProblem();
  const { data: types } = useProblemTypes();
  const [draft, setDraft] = useState<Draft>(BLANK);
  const set = (part: Partial<Draft>) => setDraft((d) => ({ ...d, ...part }));
  const typeChoices = useProblemTypeChoices(draft.problemTypeId);
  const { where } = draft;

  useEffect(() => {
    if (!open) return;
    setDraft(editing ? {
      problemTypeId: editing.problemTypeId, source: editing.source, priority: editing.priority, description: editing.description, where: whereOf(editing),
      reporterName: editing.reporterName, reporterContact: editing.reporterContact ?? "", reportedAt: dayjs(editing.reportedAt),
    } : { ...BLANK, source: start?.source ?? "Phone", description: start?.description ?? "", reporterName: start?.reporterName ?? "", where: { ...NOWHERE, consumerId: start?.consumerId ?? null, assetId: start?.assetId ?? null } });
    // Only when it opens: what is typed stays when the page behind it refreshes.
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);

  // The kind of problem is known by its code; the list may still be loading when the form opens.
  const suggested = open && !editing && start?.problemCode ? types?.find((t) => t.isActive && t.code === start.problemCode)?.id : undefined;
  const problemTypeId = draft.problemTypeId ?? suggested ?? null;
  const type = types?.find((t) => t.id === problemTypeId);

  const asked = useSettled<SimilarQuery>({
    problemTypeId: problemTypeId ?? undefined, consumerId: where.consumerId ?? undefined, assetId: where.assetId ?? undefined,
    ...(where.at.lat !== null && where.at.lng !== null ? { latitude: where.at.lat, longitude: where.at.lng } : {}), exceptId: editing?.id,
  });
  const similar = useSimilarProblems(asked, open && !!(asked.consumerId || asked.assetId || asked.latitude !== undefined));
  const ready = !!problemTypeId && !!draft.description.trim() && isSomewhere(where) && (!!draft.reporterName.trim() || !!where.consumerId);

  return (
    <Modal open={open} title={editing ? `Correct ${editing.requestNumber}` : "Report a problem"} okText={editing ? "Save" : "Save the report"} width={720} onCancel={onClose} destroyOnHidden maskClosable={false}
      okButtonProps={{ disabled: !ready, loading: save.isPending }}
      onOk={async () => {
        const saved = await save.mutateAsync({ id: editing?.id ?? null, body: {
          problemTypeId: problemTypeId!, source: draft.source, description: draft.description.trim(), reporterName: draft.reporterName.trim() || null, reporterContact: draft.reporterContact.trim() || null,
          priority: draft.priority, reportedAt: draft.reportedAt?.toISOString() ?? null, ...toPlace(where),
        } });
        onSaved?.(saved);
        onClose();
      }}>
      <Form layout="vertical">
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label="What is the problem" required>
            <WithAdd add={<AddProblemType onCreated={(id) => set({ problemTypeId: id })} />}><Select showSearch optionFilterProp="label" placeholder="Choose the kind of problem" value={problemTypeId ?? undefined} onChange={(v: string) => set({ problemTypeId: v })} options={typeChoices} /></WithAdd>
          </Form.Item>
          <Form.Item label="Priority">
            <Select allowClear placeholder={type ? `Usual for this: ${type.defaultPriority}` : "Usual for the problem"} value={draft.priority ?? undefined} onChange={(v) => set({ priority: v ?? null })} options={PRIORITIES.map((p) => ({ value: p, label: p }))} />
          </Form.Item>
        </div>
        <Form.Item label="What was seen" required><Input.TextArea rows={2} maxLength={1000} placeholder="Water coming up through the road since last night" value={draft.description} onChange={(e) => set({ description: e.target.value })} /></Form.Item>
        <WhereFields value={where} onChange={(w) => set({ where: w })} consumerLabel={editing?.consumerName ? `${editing.accountNo} · ${editing.consumerName}` : start?.consumerLabel} />
        <SimilarList found={similar.data ?? []} hint="Save this report anyway, so this person is on record. The office can put both under one job." />
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label="Reported by" required={!where.consumerId} extra={where.consumerId ? "The consumer, if empty." : undefined}><Input maxLength={200} value={draft.reporterName} onChange={(e) => set({ reporterName: e.target.value })} /></Form.Item>
          <Form.Item label="Contact number"><Input maxLength={100} value={draft.reporterContact} onChange={(e) => set({ reporterContact: e.target.value })} /></Form.Item>
          <Form.Item label="How it was reported"><Select value={draft.source} onChange={(v) => set({ source: v })} options={choices(SOURCE_LABEL)} /></Form.Item>
          <Form.Item label="When" extra="Now if empty. Deadlines count from here."><DatePicker className="w-full" showTime={{ format: "HH:mm" }} format="MMM D, YYYY h:mm A" value={draft.reportedAt} onChange={(v) => set({ reportedAt: v })} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
        </div>
      </Form>
    </Modal>
  );
}

import { useState } from "react";
import { Card, Descriptions, Table } from "antd";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { Button } from "@onepunch/ui/components/button/button";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney, formatReading } from "@/shared/utils/format";
import { LINE_LABEL } from "../constants/label.const";
import { JOB_CREATE, JOB_EXECUTE } from "../constants/permission.const";
import { useCrews, useSaveJobLines } from "../hooks/use-maintenance-queries";
import type { JobLine, JobOrderDetail, LineKind } from "../models/maintenance.model";
import { isPlanning, mayRecordUse, suggestUse, toDraft, toLines, type LineDraft } from "../utils/job-rules";
import { JobLinesEditor } from "./job-lines-editor";

/** Materials, labor and other costs: the estimate while it is planned, what was used beside it once work started. */
export function JobCostsCard({ detail }: { detail: JobOrderDetail }) {
  const { job, lines } = detail;
  const currency = useCurrency();
  const save = useSaveJobLines();
  const [draft, setDraft] = useState<LineDraft[] | null>(null);
  const mayPlan = useHasPermission(JOB_CREATE);
  const mayWork = useHasPermission(JOB_EXECUTE);
  const planning = isPlanning(job.status);
  const recording = mayRecordUse(job.status);
  const mayEdit = (planning && mayPlan) || (recording && mayWork);
  const { data: crews } = useCrews(recording && mayWork);
  const ready = draft && toLines(draft, recording);
  const money = (v: number) => formatMoney(v, currency);
  const sum = (kind: LineKind, used: boolean) => lines.filter((l) => l.kind === kind).reduce((t, l) => t + (used ? l.usedCost : l.plannedCost), 0);
  const edit = () => setDraft(job.status === "Done" ? suggestUse(detail, crews, detail.workHours ?? 0) : lines.map((l) => toDraft(l, recording)));

  return (
    <Card title="Materials, labor and costs"
      extra={mayEdit && (draft ? (
        <div className="flex gap-2">
          <Button size="small" onClick={() => setDraft(null)}>Back</Button>
          <Button size="small" type="primary" disabled={!ready} loading={save.isPending} onClick={async () => { await save.mutateAsync({ id: job.id, body: ready! }); setDraft(null); }}>Save</Button>
        </div>
      ) : <Button size="small" onClick={edit}>{planning ? "Change the estimate" : "Record what was used"}</Button>)}>
      {draft && mayEdit ? <JobLinesEditor value={draft} onChange={setDraft} used={recording} crewId={job.crewId} /> : (
        <>
          <Table<JobLine> size="small" rowKey="id" pagination={false} scroll={{ x: "max-content" }} dataSource={lines} locale={{ emptyText: planning ? "No estimate yet." : "Nothing recorded." }}
            columns={[
              { title: "Item", dataIndex: "description", render: (v: string, l) => <>{v}<div className="text-xs text-gray-500">{LINE_LABEL[l.kind]}</div></> },
              { title: "Each", key: "u", align: "right", render: (_, l) => `${money(l.unitCost)}${l.unit ? ` / ${l.unit}` : ""}` },
              { title: "Planned", dataIndex: "planned", align: "right", render: (v: number) => (v > 0 ? formatReading(v) : "—") },
              ...(planning ? [] : [{ title: "Used", dataIndex: "used", align: "right" as const, render: (v: number) => formatReading(v) }]),
              { title: "Cost", key: "c", align: "right", render: (_, l) => money(planning ? l.plannedCost : l.usedCost) },
            ]} />
          <Descriptions className="mt-4" size="small" column={{ xs: 1, sm: 2 }}>
            <Descriptions.Item label="Estimate">{money(job.estimatedCost)}</Descriptions.Item>
            {!planning && <Descriptions.Item label="Actual cost">{money(job.actualCost)}{job.estimatedCost > 0 && job.actualCost > job.estimatedCost && ` (${money(job.actualCost - job.estimatedCost)} over)`}</Descriptions.Item>}
            {!planning && lines.length > 0 && <Descriptions.Item label="Of which">{(Object.keys(LINE_LABEL) as LineKind[]).filter((k) => sum(k, true) > 0).map((k) => `${LINE_LABEL[k]} ${money(sum(k, true))}`).join(", ") || "—"}</Descriptions.Item>}
            {detail.waterLost !== null && <Descriptions.Item label="Water lost">{detail.waterCost === null ? `${formatReading(detail.waterLost)} m³. Set the cost of 1 m³ in Settings, Repairs.` : `${money(detail.waterCost)} (${formatReading(detail.waterLost)} m³ at ${money(detail.waterUnitCost!)})`}</Descriptions.Item>}
            {detail.waterCost !== null && <Descriptions.Item label="Total loss, work and water"><strong>{money(job.actualCost + detail.waterCost)}</strong></Descriptions.Item>}
            {detail.approvedCost !== null && <Descriptions.Item label="Approved up to">{money(detail.approvedCost)}</Descriptions.Item>}
          </Descriptions>
        </>
      )}
    </Card>
  );
}

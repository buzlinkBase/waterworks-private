import { useEffect, useState } from "react";
import { Form, Input, InputNumber, Modal, Select, Switch, Tag } from "antd";
import { EditOutlined, PlusOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ActiveTag } from "@/shared/components/active-tag";
import { PRIORITIES } from "../constants/label.const";
import { MAINTENANCE_MANAGE } from "../constants/permission.const";
import { useProblemTypes, useSaveProblemType } from "../hooks/use-maintenance-queries";
import type { Priority, ProblemType } from "../models/maintenance.model";
import { checklistOf } from "../utils/job-rules";

type Hours = Record<Priority, { response: number | null; repair: number | null }>;
const noHours = (): Hours => ({ Emergency: { response: null, repair: null }, High: { response: null, repair: null }, Normal: { response: null, repair: null }, Low: { response: null, repair: null } });
/** Both hours, or neither; and not done before it is started. */
const wrong = ({ response, repair }: Hours[Priority]) => (response === null) !== (repair === null) || (response !== null && repair !== null && repair < response);
interface Draft { code: string; name: string; defaultPriority: Priority; isLeak: boolean; checklist: string; sortOrder: number; isActive: boolean; hours: Hours }

/** A new one goes last in the lists. */
export const nextSortOrder = (types: ProblemType[] | undefined) => Math.max(0, ...(types ?? []).map((t) => t.sortOrder)) + 1;

/** The kinds of problem people report, with how soon each has to be started and finished. */
export function ProblemTypeTab() {
  const { data, isLoading } = useProblemTypes();
  const [editing, setEditing] = useState<ProblemType | "new" | null>(null);
  return (
    <>
      <div className="mb-3 flex justify-end"><PermissionGate permission={MAINTENANCE_MANAGE}><Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add problem type</Button></PermissionGate></div>
      <FitTable<ProblemType> rowKey="id" size="middle" loading={isLoading} dataSource={data ?? []} pagination={false} locale={{ emptyText: "No problem types yet." }}
        columns={[
          { title: "Code", dataIndex: "code" },
          { title: "Name", dataIndex: "name", render: (v: string, t) => <>{v}{t.isLeak && <Tag className="ml-2" color="blue">Leak</Tag>}</> },
          { title: "Usual priority", dataIndex: "defaultPriority" },
          { title: "Start / finish within", key: "t", render: (_, t) => { const usual = t.targets.find((x) => x.priority === t.defaultPriority); return usual ? `${usual.responseHours} / ${usual.repairHours} hours` : "No target"; } },
          { title: "Checklist", key: "c", align: "right", render: (_, t) => t.checklist.length || "—" },
          { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
          { title: "", key: "x", render: (_, t) => <PermissionGate permission={MAINTENANCE_MANAGE}><IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(t)} /></PermissionGate> },
        ]} />
      <ProblemTypeModal editing={editing} nextOrder={nextSortOrder(data)} onClose={() => setEditing(null)} />
    </>
  );
}

export function ProblemTypeModal({ editing, nextOrder, onClose, onSaved }: { editing: ProblemType | "new" | null; nextOrder: number; onClose: () => void; onSaved?: (type: ProblemType) => void }) {
  const save = useSaveProblemType();
  const [draft, setDraft] = useState<Draft | null>(null);
  const row = editing === "new" ? null : editing;
  useEffect(() => {
    if (!editing) return;
    const hours = noHours();
    for (const t of row?.targets ?? []) hours[t.priority] = { response: t.responseHours, repair: t.repairHours };
    setDraft(row ? { code: row.code, name: row.name, defaultPriority: row.defaultPriority, isLeak: row.isLeak, checklist: row.checklist.join("\n"), sortOrder: row.sortOrder, isActive: row.isActive, hours }
      : { code: "", name: "", defaultPriority: "Normal", isLeak: false, checklist: "", sortOrder: nextOrder, isActive: true, hours });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [editing]);
  const set = (part: Partial<Draft>) => setDraft((d) => d && { ...d, ...part });
  const ready = !!draft?.code.trim() && !!draft.name.trim() && !PRIORITIES.some((p) => wrong(draft.hours[p]));
  return (
    <Modal open={editing !== null} title={row ? `Edit ${row.name}` : "Add problem type"} okText="Save" width={600} maskClosable={false} onCancel={onClose} okButtonProps={{ disabled: !ready, loading: save.isPending }}
      onOk={async () => {
        const { hours, checklist, ...rest } = draft!;
        const saved = await save.mutateAsync({ id: row?.id ?? null, body: {
          ...rest, code: rest.code.trim(), name: rest.name.trim(), checklist: checklistOf(checklist),
          targets: PRIORITIES.filter((p) => hours[p].response !== null).map((p) => ({ priority: p, responseHours: hours[p].response!, repairHours: hours[p].repair! })),
        } });
        onSaved?.(saved);
        onClose();
      }}>
      {draft && (
        <Form layout="vertical">
          <div className="grid gap-x-3 sm:grid-cols-2">
            <Form.Item label="Code" required><Input maxLength={16} value={draft.code} onChange={(e) => set({ code: e.target.value })} /></Form.Item>
            <Form.Item label="Name" required><Input maxLength={100} value={draft.name} onChange={(e) => set({ name: e.target.value })} /></Form.Item>
            <Form.Item label="Usual priority"><Select value={draft.defaultPriority} onChange={(defaultPriority) => set({ defaultPriority })} options={PRIORITIES.map((p) => ({ value: p, label: p }))} /></Form.Item>
            <Form.Item label="Order"><InputNumber className="w-full!" min={0} precision={0} value={draft.sortOrder} onChange={(v) => set({ sortOrder: v ?? 0 })} /></Form.Item>
          </div>
          <Form.Item label="Hours to start and to finish, from the report" extra="Leave a priority empty for no deadline.">
            <div className="grid grid-cols-[6rem_1fr_1fr] items-center gap-2">
              {PRIORITIES.map((p) => {
                const h = draft.hours[p];
                const change = (part: Partial<Hours[Priority]>) => set({ hours: { ...draft.hours, [p]: { ...h, ...part } } });
                return [
                  <span key={p}>{p}</span>,
                  <InputNumber key={`${p}-start`} aria-label={`${p}: hours to start`} className="w-full!" min={1} max={8760} precision={0} placeholder="Start" status={wrong(h) ? "error" : undefined} value={h.response} onChange={(response) => change({ response })} />,
                  <InputNumber key={`${p}-finish`} aria-label={`${p}: hours to finish`} className="w-full!" min={1} max={8760} precision={0} placeholder="Finish" status={wrong(h) ? "error" : undefined} value={h.repair} onChange={(repair) => change({ repair })} />,
                ];
              })}
            </div>
          </Form.Item>
          <Form.Item label="Checklist" extra="One line each. Copied to every new job of this type."><Input.TextArea autoSize={{ minRows: 3, maxRows: 10 }} value={draft.checklist} onChange={(e) => set({ checklist: e.target.value })} /></Form.Item>
          <div className="flex flex-wrap gap-8">
            <Form.Item label="Water is lost" tooltip="The crew is asked how much water was lost, and it counts in the leak report."><Switch checked={draft.isLeak} onChange={(isLeak) => set({ isLeak })} /></Form.Item>
            <Form.Item label="Active"><Switch checked={draft.isActive} onChange={(isActive) => set({ isActive })} /></Form.Item>
          </div>
        </Form>
      )}
    </Modal>
  );
}

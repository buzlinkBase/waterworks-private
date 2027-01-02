import { useEffect, useState } from "react";
import { AutoComplete, Form, Input, InputNumber, Modal, Radio, Switch, Tag } from "antd";
import { DeleteOutlined, EditOutlined, PlusOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ActiveTag } from "@/shared/components/active-tag";
import { MAINTENANCE_MANAGE } from "../constants/permission.const";
import { useCrews, useFieldPeople, useSaveCrew } from "../hooks/use-maintenance-queries";
import type { Crew, CrewMember } from "../models/maintenance.model";

type Member = Omit<CrewMember, "name"> & { key: number; name: string };
interface Draft { name: string; notes: string; isActive: boolean; members: Member[] }
let made = 0;

/** The teams jobs are given to, with each person's hourly rate for the labor cost. */
export function CrewTab() {
  const { data, isLoading } = useCrews();
  const [editing, setEditing] = useState<Crew | "new" | null>(null);
  return (
    <>
      <div className="mb-3 flex justify-end"><PermissionGate permission={MAINTENANCE_MANAGE}><Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add crew</Button></PermissionGate></div>
      <FitTable<Crew> rowKey="id" size="middle" loading={isLoading} dataSource={data ?? []} pagination={false} locale={{ emptyText: "No crews yet." }}
        columns={[
          { title: "Name", dataIndex: "name", render: (v: string, c) => <>{v}{c.notes && <div className="text-gray-500">{c.notes}</div>}</> },
          { title: "People", key: "m", render: (_, c) => c.members.map((m, i) => <Tag key={i} color={m.isLeader ? "gold" : undefined}>{m.name}{m.isLeader && " (leader)"}</Tag>) },
          { title: "Open jobs", dataIndex: "openJobs", align: "right" },
          { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
          { title: "", key: "x", render: (_, c) => <PermissionGate permission={MAINTENANCE_MANAGE}><IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(c)} /></PermissionGate> },
        ]} />
      <CrewModal editing={editing} onClose={() => setEditing(null)} />
    </>
  );
}

function CrewModal({ editing, onClose }: { editing: Crew | "new" | null; onClose: () => void }) {
  const save = useSaveCrew();
  const { data: people } = useFieldPeople(editing !== null);
  const [draft, setDraft] = useState<Draft>({ name: "", notes: "", isActive: true, members: [] });
  const row = editing === "new" ? null : editing;
  useEffect(() => {
    if (editing) setDraft(row ? { name: row.name, notes: row.notes ?? "", isActive: row.isActive, members: row.members.map((m) => ({ ...m, name: m.name ?? "", key: ++made })) } : { name: "", notes: "", isActive: true, members: [] });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [editing]);
  const set = (part: Partial<Draft>) => setDraft((d) => ({ ...d, ...part }));
  const change = (key: number, part: Partial<Member>) => set({ members: draft.members.map((m) => (m.key === key ? { ...m, ...part } : m)) });
  const ready = !!draft.name.trim() && draft.members.every((m) => m.name.trim());
  return (
    <Modal open={editing !== null} title={row ? `Edit ${row.name}` : "Add crew"} okText="Save" width={620} maskClosable={false} onCancel={onClose} okButtonProps={{ disabled: !ready, loading: save.isPending }}
      onOk={async () => {
        await save.mutateAsync({ id: row?.id ?? null, body: { name: draft.name.trim(), notes: draft.notes.trim() || null, isActive: draft.isActive, members: draft.members.map(({ userId, name, isLeader, hourlyRate }) => ({ userId, name: name.trim(), isLeader, hourlyRate })) } });
        onClose();
      }}>
      <Form layout="vertical">
        <Form.Item label="Name" required><Input maxLength={100} placeholder="Repair team A" value={draft.name} onChange={(e) => set({ name: e.target.value })} /></Form.Item>
        <Form.Item label="People" extra="Choose someone who signs in, so the jobs show on their My jobs page, or type the name of someone who doesn't. The rate is the cost of one hour.">
          <div className="flex flex-col gap-2">
            {draft.members.map((m) => (
              <div key={m.key} className="flex items-center gap-2">
                <AutoComplete className="min-w-0 flex-1" aria-label="Name" maxLength={200} placeholder="Name" value={m.name} filterOption={(typed, o) => String(o?.value ?? "").toLowerCase().includes(typed.toLowerCase())}
                  options={(people ?? []).filter((p) => !draft.members.some((x) => x.userId === p.userId && x.key !== m.key)).map((p) => ({ value: p.name }))}
                  onChange={(name: string) => change(m.key, { name, userId: people?.find((p) => p.name === name)?.userId ?? null })} />
                <InputNumber className="w-28!" aria-label="Rate for one hour" min={0} precision={2} suffix="/hr" value={m.hourlyRate} onChange={(v) => change(m.key, { hourlyRate: v ?? 0 })} />
                <Radio checked={m.isLeader} onChange={() => set({ members: draft.members.map((x) => ({ ...x, isLeader: x.key === m.key })) })}>Leader</Radio>
                <IconAction title="Remove" icon={<DeleteOutlined />} danger onClick={() => set({ members: draft.members.filter((x) => x.key !== m.key) })} />
              </div>
            ))}
            <div><Button size="small" icon={<PlusOutlined />} onClick={() => set({ members: [...draft.members, { key: ++made, userId: null, name: "", isLeader: draft.members.length === 0, hourlyRate: 0 }] })}>Add a person</Button></div>
          </div>
        </Form.Item>
        <Form.Item label="Notes"><Input maxLength={500} value={draft.notes} onChange={(e) => set({ notes: e.target.value })} /></Form.Item>
        {row && <Form.Item label="Active"><Switch checked={draft.isActive} onChange={(isActive) => set({ isActive })} /></Form.Item>}
      </Form>
    </Modal>
  );
}

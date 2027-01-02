import { useMemo, useState } from "react";
import { Input } from "antd";
import { EditOutlined, PlusOutlined } from "@ant-design/icons";
import { z } from "zod";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ActiveTag } from "@/shared/components/active-tag";
import { EditModal } from "@/shared/components/edit-modal";
import { NumberField, SwitchField, TextField } from "@/shared/components/form-fields";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { MAINTENANCE_MANAGE } from "../constants/permission.const";
import { useMaterials, useSaveMaterial } from "../hooks/use-maintenance-queries";
import type { Material } from "../models/maintenance.model";

const schema = z.object({
  code: z.string().trim().min(1, "Code is required").max(30, "At most 30 characters"),
  name: z.string().trim().min(1, "Name is required").max(200, "At most 200 characters"),
  category: z.string().trim().max(100, "At most 100 characters").nullable(),
  unit: z.string().trim().min(1, "Unit is required").max(20, "At most 20 characters"),
  unitCost: z.number({ error: "Enter the price" }).min(0),
  isActive: z.boolean(),
});
type FormValues = z.infer<typeof schema>;

/** The price list of materials. Jobs copy the price of the day, so a change here leaves past jobs as they are. */
export function MaterialTab() {
  const currency = useCurrency();
  const { data, isLoading } = useMaterials();
  const save = useSaveMaterial();
  const [search, setSearch] = useState("");
  const [editing, setEditing] = useState<Material | "new" | null>(null);
  const initial: FormValues = useMemo(() => (editing && editing !== "new"
    ? { code: editing.code, name: editing.name, category: editing.category, unit: editing.unit, unitCost: editing.unitCost, isActive: editing.isActive }
    : { code: "", name: "", category: null, unit: "pc", unitCost: 0, isActive: true }), [editing]);
  const wanted = search.trim().toLowerCase();
  const rows = (data ?? []).filter((m) => !wanted || [m.code, m.name, m.category].some((x) => x?.toLowerCase().includes(wanted)));
  return (
    <>
      <div className="mb-3 flex flex-wrap justify-between gap-2">
        <Input.Search allowClear className="w-72!" placeholder="Code, name or category" value={search} onChange={(e) => setSearch(e.target.value)} />
        <PermissionGate permission={MAINTENANCE_MANAGE}><Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add material</Button></PermissionGate>
      </div>
      <FitTable<Material> rowKey="id" size="middle" loading={isLoading} dataSource={rows} pagination={{ pageSize: 50, hideOnSinglePage: true, showSizeChanger: false }} locale={{ emptyText: wanted ? "No materials match." : "No materials yet. Add the pipes, fittings and parts your crews use." }}
        columns={[
          { title: "Code", dataIndex: "code" },
          { title: "Name", dataIndex: "name" },
          { title: "Category", dataIndex: "category", render: (v: string | null) => v ?? "—" },
          { title: "Unit", dataIndex: "unit" },
          { title: "Price", dataIndex: "unitCost", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
          { title: "", key: "x", render: (_, m) => <PermissionGate permission={MAINTENANCE_MANAGE}><IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(m)} /></PermissionGate> },
        ]} />
      <EditModal<FormValues> open={editing !== null} title={editing === "new" ? "Add material" : "Edit material"} schema={schema} initial={initial} saving={save.isPending} onClose={() => setEditing(null)}
        onSave={async (values) => { await save.mutateAsync({ id: editing && editing !== "new" ? editing.id : null, body: { ...values, category: values.category || null } }); setEditing(null); }}>
        {(control) => (
          <>
            <TextField control={control} name="code" label="Code" required maxLength={30} />
            <TextField control={control} name="name" label="Name" required maxLength={200} placeholder="PVC pipe 1/2 inch" />
            <TextField control={control} name="category" label="Category" maxLength={100} placeholder="Pipes" />
            <TextField control={control} name="unit" label="Unit" required maxLength={20} placeholder="pc, m, roll" />
            <NumberField control={control} name="unitCost" label="Price for one" min={0} precision={2} hint="New jobs use this price. Past jobs keep theirs." />
            <SwitchField control={control} name="isActive" label="Status" />
          </>
        )}
      </EditModal>
    </>
  );
}

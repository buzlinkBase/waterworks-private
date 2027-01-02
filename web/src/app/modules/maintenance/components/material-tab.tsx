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
import { NumberField, SelectField, SwitchField, TextField } from "@/shared/components/form-fields";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { MAINTENANCE_MANAGE } from "../constants/permission.const";
import { useMaterialCategories, useMaterials, useMaterialUnits, useSaveMaterial } from "../hooks/use-maintenance-queries";
import type { Material, MaterialGroup } from "../models/maintenance.model";
import { AddMaterialCategory, AddUnit } from "./add-material-group";

const schema = z.object({
  code: z.string().trim().min(1, "Code is required").max(32, "At most 32 characters"),
  name: z.string().trim().min(1, "Name is required").max(200, "At most 200 characters"),
  categoryId: z.string().nullable(),
  unitId: z.string({ error: "Choose the unit" }).min(1, "Choose the unit"),
  unitCost: z.number({ error: "Enter the price" }).min(0),
  isActive: z.boolean(),
});
type FormValues = z.infer<typeof schema>;

/** The company's shared items, with their price on a job. Jobs copy the price of the day, so a change here leaves past jobs as they are. */
export function MaterialTab() {
  const currency = useCurrency();
  const { data, isLoading } = useMaterials();
  const [search, setSearch] = useState("");
  const [editing, setEditing] = useState<Material | "new" | null>(null);
  const wanted = search.trim().toLowerCase();
  const rows = (data ?? []).filter((m) => !wanted || [m.code, m.name, m.category].some((x) => x?.toLowerCase().includes(wanted)));
  return (
    <>
      <div className="mb-3 flex flex-wrap justify-between gap-2">
        <Input.Search allowClear className="w-72!" placeholder="Code, name or category" value={search} onChange={(e) => setSearch(e.target.value)} />
        <PermissionGate permission={MAINTENANCE_MANAGE}><Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add material</Button></PermissionGate>
      </div>
      <p className="mt-0 mb-3 text-gray-500">These are the company's items, shared with Admin and its other apps. Only the price is kept here.</p>
      <FitTable<Material> rowKey="id" size="middle" loading={isLoading} dataSource={rows} pagination={{ pageSize: 50, hideOnSinglePage: true, showSizeChanger: false }} locale={{ emptyText: wanted ? "No materials match." : "No materials yet. Add the pipes, fittings and parts your crews use." }}
        columns={[
          { title: "Code", dataIndex: "code" },
          { title: "Name", dataIndex: "name" },
          { title: "Category", dataIndex: "category", render: (v: string | null) => v ?? "—" },
          { title: "Unit", dataIndex: "unit" },
          { title: "Price", dataIndex: "unitCost", align: "right", render: (v: number) => (v > 0 ? formatMoney(v, currency) : <span className="text-gray-500">Not set</span>) },
          { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
          { title: "", key: "x", render: (_, m) => <PermissionGate permission={MAINTENANCE_MANAGE}><IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(m)} /></PermissionGate> },
        ]} />
      <MaterialModal editing={editing} onClose={() => setEditing(null)} />
    </>
  );
}

/** The active ones, and the one already chosen though it is no longer active. */
const groupOptions = (rows: MaterialGroup[] | undefined, chosen: string | null | undefined, label: (g: MaterialGroup) => string) =>
  (rows ?? []).filter((g) => g.isActive || g.id === chosen).map((g) => ({ value: g.id, label: label(g) }));

export function MaterialModal({ editing, onClose, onSaved }: { editing: Material | "new" | null; onClose: () => void; onSaved?: (material: Material) => void }) {
  const save = useSaveMaterial();
  const { data: units } = useMaterialUnits(editing !== null);
  const { data: categories } = useMaterialCategories(editing !== null);
  const row = editing === "new" ? null : editing;
  const initial: FormValues = useMemo(() => (row
    ? { code: row.code, name: row.name, categoryId: row.categoryId, unitId: row.unitId, unitCost: row.unitCost, isActive: row.isActive }
    : { code: "", name: "", categoryId: null, unitId: "", unitCost: 0, isActive: true }), [row]);
  return (
    <EditModal<FormValues> open={editing !== null} title={row ? "Edit material" : "Add material"} schema={schema} initial={initial} saving={save.isPending} onClose={onClose}
      onSave={async (values) => { const saved = await save.mutateAsync({ id: row?.id ?? null, body: values }); onSaved?.(saved); onClose(); }}>
      {(control) => (
        <>
          <TextField control={control} name="code" label="Code" required maxLength={32} />
          <TextField control={control} name="name" label="Name" required maxLength={200} placeholder="PVC pipe 1/2 inch" />
          <SelectField control={control} name="categoryId" label="Category" allowClear options={groupOptions(categories, row?.categoryId, (g) => g.name)} renderAdd={(choose) => <AddMaterialCategory onCreated={choose} />} />
          <SelectField control={control} name="unitId" label="Unit" required disabled={!!row} placeholder="Piece, meter, roll" options={groupOptions(units, row?.unitId, (g) => `${g.name} (${g.code})`)}
            hint={row ? "The unit stays as it is: stock may be counted in it." : undefined} renderAdd={(choose) => <AddUnit onCreated={choose} />} />
          <NumberField control={control} name="unitCost" label="Price for one" min={0} precision={2} hint="New jobs use this price. Past jobs keep theirs." />
          <SwitchField control={control} name="isActive" label="Status" />
        </>
      )}
    </EditModal>
  );
}

import { useMemo, useState } from "react";
import { Button, Select } from "antd";
import { EditOutlined, PlusOutlined } from "@ant-design/icons";
import { z } from "zod";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { ActiveTag } from "@/shared/components/active-tag";
import { EditModal } from "@/shared/components/edit-modal";
import { NumberField, SelectField, SwitchField, TextField } from "@/shared/components/form-fields";
import { useBarangays, useSaveZone, useZones } from "../hooks/use-structure-queries";
import { AddBarangay } from "./add-config";
import type { ZoneDto } from "../models/structure.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const schema = z.object({
  barangayId: z.string({ error: "Choose the barangay" }).min(1, "Choose the barangay"),
  code: z.string().trim().min(1, "Code is required").max(16, "At most 16 characters"),
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
  isActive: z.boolean(),
  sortOrder: z.number().int().min(1, "At least 1").max(100_000, "At most 100,000").nullable(),
});
type Form = z.infer<typeof schema>;

export function ZoneTab() {
  const [barangayFilter, setBarangayFilter] = useState<string | undefined>();
  const { data: barangays } = useBarangays();
  const { data, isLoading } = useZones(barangayFilter);
  const save = useSaveZone();
  const [editing, setEditing] = useState<ZoneDto | "new" | null>(null);
  const options = useMemo(() => (barangays ?? []).filter((b) => b.isActive || (editing && editing !== "new" && editing.barangayId === b.id)).map((b) => ({ value: b.id, label: b.name })), [barangays, editing]);
  const initial: Form = editing && editing !== "new"
    ? { barangayId: editing.barangayId, code: editing.code, name: editing.name, isActive: editing.isActive, sortOrder: editing.sortOrder }
    : { barangayId: barangayFilter ?? "", code: "", name: "", isActive: true, sortOrder: null };

  return (
    <>
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <Select
          allowClear showSearch optionFilterProp="label" placeholder="All barangays" className="w-64"
          value={barangayFilter} onChange={setBarangayFilter}
          options={(barangays ?? []).map((b) => ({ value: b.id, label: b.name }))}
        />
        <PermissionGate permission="waterworks:Structure:Create">
          <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add zone</Button>
        </PermissionGate>
      </div>
      <FitTable<ZoneDto>
        rowKey="id" size="middle" loading={isLoading} dataSource={data ?? []} pagination={false}
        locale={{ emptyText: "No zones yet. Add a barangay first, then its zones." }}
        columns={[
          { title: "Barangay", dataIndex: "barangayName" },
          { title: "Code", dataIndex: "code", width: 120 },
          { title: "Zone", dataIndex: "name" },
          { title: "Routes", dataIndex: "routeCount", width: 100, align: "right" },
          { title: "Order", dataIndex: "sortOrder", width: 80, align: "right" },
          { title: "Status", dataIndex: "isActive", width: 120, render: (v: boolean) => <ActiveTag active={v} /> },
          {
            title: "", key: "edit", width: 56,
            render: (_, row) => (
              <PermissionGate permission="waterworks:Structure:Edit">
                <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(row)} />
              </PermissionGate>
            ),
          },
        ]}
      />
      <EditModal<Form>
        open={editing !== null}
        title={editing === "new" ? "Add zone" : "Edit zone"}
        schema={schema}
        initial={initial}
        saving={save.isPending}
        onClose={() => setEditing(null)}
        onSave={async (values) => {
          await save.mutateAsync({ id: editing && editing !== "new" ? editing.id : null, body: values });
          setEditing(null);
        }}
      >
        {(control) => (
          <>
            <SelectField control={control} name="barangayId" label="Barangay" required options={options} placeholder="Choose the barangay"
              renderAdd={(choose) => <AddBarangay onCreated={choose} />} />
            <TextField control={control} name="code" label="Code" required maxLength={16} />
            <TextField control={control} name="name" label="Name" required maxLength={100} />
            <NumberField control={control} name="sortOrder" label="Order" min={1} max={100000} precision={0} placeholder="Last"
              hint="Its place among the zones of the barangay, in lists and printed bills. Leave gaps (10, 20, 30) to put one in between later." />
            <SwitchField control={control} name="isActive" label="Status" />
          </>
        )}
      </EditModal>
    </>
  );
}

import { useState } from "react";
import { Button } from "antd";
import { EditOutlined, PlusOutlined } from "@ant-design/icons";
import { z } from "zod";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { ActiveTag } from "@/shared/components/active-tag";
import { EditModal } from "@/shared/components/edit-modal";
import { SwitchField, TextField } from "@/shared/components/form-fields";
import { useBarangays, useSaveBarangay } from "../hooks/use-structure-queries";
import type { BarangayDto } from "../models/structure.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const schema = z.object({
  code: z.string().trim().min(1, "Code is required").max(16, "At most 16 characters"),
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
  isActive: z.boolean(),
});
type Form = z.infer<typeof schema>;
const BLANK: Form = { code: "", name: "", isActive: true };

export function BarangayTab() {
  const { data, isLoading } = useBarangays();
  const save = useSaveBarangay();
  const [editing, setEditing] = useState<BarangayDto | "new" | null>(null);
  const initial: Form = editing && editing !== "new" ? { code: editing.code, name: editing.name, isActive: editing.isActive } : BLANK;

  return (
    <>
      <div className="mb-3 flex justify-end">
        <PermissionGate permission="waterworks:Structure:Create">
          <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add barangay</Button>
        </PermissionGate>
      </div>
      <FitTable<BarangayDto>
        rowKey="id"
        size="middle"
        loading={isLoading}
        dataSource={data ?? []}
        pagination={false}
        locale={{ emptyText: "No barangays yet. Add the first one, or load a consumers file that names them." }}
        columns={[
          { title: "Code", dataIndex: "code", width: 140 },
          { title: "Name", dataIndex: "name" },
          { title: "Zones", dataIndex: "zoneCount", width: 100, align: "right" },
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
        title={editing === "new" ? "Add barangay" : "Edit barangay"}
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
            <TextField control={control} name="code" label="Code" required maxLength={16} />
            <TextField control={control} name="name" label="Name" required maxLength={100} />
            <SwitchField control={control} name="isActive" label="Status" />
          </>
        )}
      </EditModal>
    </>
  );
}

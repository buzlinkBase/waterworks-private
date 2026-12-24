import { useState } from "react";
import { Button } from "antd";
import { EditOutlined, PlusOutlined } from "@ant-design/icons";
import { z } from "zod";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { ActiveTag } from "@/shared/components/active-tag";
import { EditModal } from "@/shared/components/edit-modal";
import { SwitchField, TextField } from "@/shared/components/form-fields";
import { useMeterBrands, useSaveMeterBrand } from "../hooks/use-master-data-queries";
import type { MeterBrandDto } from "../models/master-data.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const schema = z.object({
  code: z.string().trim().min(1, "Code is required").max(16, "At most 16 characters"),
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
  isActive: z.boolean(),
});
type Form = z.infer<typeof schema>;

export function MeterBrandTab() {
  const { data, isLoading } = useMeterBrands();
  const save = useSaveMeterBrand();
  const [editing, setEditing] = useState<MeterBrandDto | "new" | null>(null);
  const initial: Form = editing && editing !== "new"
    ? { code: editing.code, name: editing.name, isActive: editing.isActive }
    : { code: "", name: "", isActive: true };

  return (
    <>
      <div className="mb-3 flex justify-end gap-2">
        <ImportButton kinds={["meter-brands"]} />
        <PermissionGate permission="waterworks:Master Data:Create">
          <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add meter brand</Button>
        </PermissionGate>
      </div>
      <FitTable<MeterBrandDto>
        rowKey="id" size="middle" loading={isLoading} dataSource={data ?? []} pagination={false}
        locale={{ emptyText: "No meter brands yet." }}
        columns={[
          { title: "Code", dataIndex: "code", width: 140 },
          { title: "Name", dataIndex: "name" },
          { title: "Status", dataIndex: "isActive", width: 120, render: (v: boolean) => <ActiveTag active={v} /> },
          {
            title: "", key: "edit", width: 56,
            render: (_, row) => (
              <PermissionGate permission="waterworks:Master Data:Edit">
                <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(row)} />
              </PermissionGate>
            ),
          },
        ]}
      />
      <EditModal<Form>
        open={editing !== null}
        title={editing === "new" ? "Add meter brand" : "Edit meter brand"}
        schema={schema} initial={initial} saving={save.isPending}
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

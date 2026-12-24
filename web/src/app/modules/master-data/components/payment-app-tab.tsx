import { useState } from "react";
import { Button } from "antd";
import { EditOutlined, PlusOutlined } from "@ant-design/icons";
import { z } from "zod";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { ActiveTag } from "@/shared/components/active-tag";
import { EditModal } from "@/shared/components/edit-modal";
import { NumberField, SwitchField, TextField } from "@/shared/components/form-fields";
import { usePaymentApps, useSavePaymentApp } from "../hooks/use-master-data-queries";
import type { PaymentAppDto } from "../models/master-data.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const schema = z.object({
  code: z.string().trim().min(1, "Code is required").max(16, "At most 16 characters"),
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
  sortOrder: z.number({ error: "Enter a number" }).int("Whole number").min(0),
  isActive: z.boolean(),
});
type Form = z.infer<typeof schema>;

export function PaymentAppTab() {
  const { data, isLoading } = usePaymentApps();
  const save = useSavePaymentApp();
  const [editing, setEditing] = useState<PaymentAppDto | "new" | null>(null);
  const initial: Form = editing && editing !== "new"
    ? { code: editing.code, name: editing.name, sortOrder: editing.sortOrder, isActive: editing.isActive }
    : { code: "", name: "", sortOrder: Math.max(0, ...(data ?? []).map((a) => a.sortOrder)) + 1, isActive: true };

  return (
    <>
      <div className="mb-3 flex justify-end gap-2">
        <PermissionGate permission="waterworks:Master Data:Create">
          <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add payment app</Button>
        </PermissionGate>
      </div>
      <FitTable<PaymentAppDto>
        rowKey="id" size="middle" loading={isLoading} dataSource={data ?? []} pagination={false}
        locale={{ emptyText: "No payment apps yet." }}
        columns={[
          { title: "Code", dataIndex: "code", width: 140 },
          { title: "Name", dataIndex: "name" },
          { title: "Order", dataIndex: "sortOrder", width: 90, align: "right" },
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
        title={editing === "new" ? "Add payment app" : "Edit payment app"}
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
            <NumberField control={control} name="sortOrder" label="Order" min={0} precision={0} />
            <SwitchField control={control} name="isActive" label="Status" />
          </>
        )}
      </EditModal>
    </>
  );
}

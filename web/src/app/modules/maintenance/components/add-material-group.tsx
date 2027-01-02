import { z } from "zod";
import { EditModal } from "@/shared/components/edit-modal";
import { TextField } from "@/shared/components/form-fields";
import { AddButton } from "@/shared/components/with-add";
import { MAINTENANCE_MANAGE } from "../constants/permission.const";
import { useAddMaterialCategory, useAddUnit } from "../hooks/use-maintenance-queries";
import type { MaterialGroup } from "../models/maintenance.model";

const schema = z.object({
  code: z.string().trim().min(1, "Code is required").max(16, "At most 16 characters"),
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
});
type FormValues = z.infer<typeof schema>;
const BLANK: FormValues = { code: "", name: "" };

interface FormProps { title: string; open: boolean; saving: boolean; example: FormValues; add: (values: FormValues) => Promise<MaterialGroup>; close: () => void; onCreated: (id: string) => void }

function GroupModal({ title, open, saving, example, add, close, onCreated }: FormProps) {
  return (
    <EditModal<FormValues> open={open} title={title} schema={schema} initial={BLANK} saving={saving} onClose={close}
      onSave={async (values) => { onCreated((await add(values)).id); close(); }}>
      {(control) => (
        <>
          <TextField control={control} name="code" label="Code" required maxLength={16} placeholder={example.code} />
          <TextField control={control} name="name" label="Name" required maxLength={100} placeholder={example.name} />
        </>
      )}
    </EditModal>
  );
}

/** The add action of a unit select. */
export function AddUnit({ onCreated }: { onCreated: (id: string) => void }) {
  const add = useAddUnit();
  return <AddButton permission={MAINTENANCE_MANAGE} label="Add a unit" dialog={({ open, close }) => <GroupModal title="Add unit" open={open} close={close} saving={add.isPending} add={add.mutateAsync} onCreated={onCreated} example={{ code: "PC", name: "Piece" }} />} />;
}

/** The add action of a material category select. */
export function AddMaterialCategory({ onCreated }: { onCreated: (id: string) => void }) {
  const add = useAddMaterialCategory();
  return <AddButton permission={MAINTENANCE_MANAGE} label="Add a category" dialog={({ open, close }) => <GroupModal title="Add category" open={open} close={close} saving={add.isPending} add={add.mutateAsync} onCreated={onCreated} example={{ code: "PIPE", name: "Pipes" }} />} />;
}

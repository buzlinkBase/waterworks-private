import { z } from "zod";
import { AddMeterBrand } from "@/app/modules/master-data/components/add-config";
import { useMeterBrands } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { EditModal } from "@/shared/components/edit-modal";
import { SelectField, TextField } from "@/shared/components/form-fields";
import { AddButton } from "@/shared/components/with-add";
import { useSaveMeter } from "../hooks/use-meter-queries";

const schema = z.object({
  meterNo: z.string().trim().min(1, "Meter number is required").max(50, "At most 50 characters"),
  brandId: z.string().nullable().optional(),
  size: z.string().trim().max(16, "At most 16 characters").nullable().optional(),
});
type Form = z.infer<typeof schema>;
const BLANK: Form = { meterNo: "", brandId: null, size: null };

/** The add action of a meter select: a meter not yet in the stock. */
export function AddMeter({ onCreated }: { onCreated: (id: string) => void }) {
  const save = useSaveMeter();
  const { data: brands } = useMeterBrands();
  const options = (brands ?? []).filter((b) => b.isActive).map((b) => ({ value: b.id, label: b.name }));
  return (
    <AddButton permission="waterworks:Meter:Create" label="Add a meter"
      dialog={({ open, close }) => (
        <EditModal<Form> open={open} title="Add meter" schema={schema} initial={BLANK} saving={save.isPending} onClose={close}
          onSave={async (values) => {
            const saved: unknown = await save.mutateAsync({ id: null, body: { meterNo: values.meterNo, brandId: values.brandId || null, size: values.size || null, remarks: null } });
            const id = typeof saved === "string" ? saved : (saved as { id?: string } | null)?.id;
            if (id) onCreated(id);
            close();
          }}>
          {(control) => (
            <>
              <TextField control={control} name="meterNo" label="Meter number" required maxLength={50} />
              <SelectField control={control} name="brandId" label="Brand" options={options} allowClear placeholder="Choose"
                renderAdd={(choose) => <AddMeterBrand onCreated={choose} />} />
              <TextField control={control} name="size" label="Size" maxLength={16} placeholder='e.g. 1/2"' />
            </>
          )}
        </EditModal>
      )} />
  );
}

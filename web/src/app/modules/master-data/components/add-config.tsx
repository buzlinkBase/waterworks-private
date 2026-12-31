import { useMemo } from "react";
import { z } from "zod";
import { EditModal } from "@/shared/components/edit-modal";
import { NumberField, SwitchField, TextField } from "@/shared/components/form-fields";
import { AddButton } from "@/shared/components/with-add";
import { useClassifications, useFeeTypes, useSaveClassification, useSaveFeeType, useSaveMeterBrand } from "../hooks/use-master-data-queries";

const classificationSchema = z.object({
  code: z.string().trim().min(1, "Code is required").max(16, "At most 16 characters"),
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
  sortOrder: z.number({ error: "Enter a number" }).int("Whole number").min(0),
});
type ClassificationForm = z.infer<typeof classificationSchema>;

/** The add action of a classification select: add one here, then it is chosen. */
export function AddClassification({ onCreated, disabled }: { onCreated?: (id: string) => void; disabled?: boolean }) {
  const { data } = useClassifications();
  const save = useSaveClassification();
  const initial = useMemo<ClassificationForm>(() => ({ code: "", name: "", sortOrder: (data?.length ?? 0) + 1 }), [data?.length]);
  return (
    <AddButton permission="waterworks:Master Data:Create" label="Add a classification" disabled={disabled}
      dialog={({ open, close }) => (
        <EditModal<ClassificationForm> open={open} title="Add classification" schema={classificationSchema} initial={initial} saving={save.isPending} onClose={close}
          onSave={async (values) => {
            const created = (await save.mutateAsync({ id: null, body: { ...values, isActive: true } })) as { id?: string } | undefined;
            if (created?.id) onCreated?.(created.id);
            close();
          }}>
          {(control) => (
            <>
              <TextField control={control} name="code" label="Code" required maxLength={16} />
              <TextField control={control} name="name" label="Name" required maxLength={100} />
              <NumberField control={control} name="sortOrder" label="Order in lists" min={0} precision={0} />
            </>
          )}
        </EditModal>
      )} />
  );
}

const feeTypeSchema = z.object({
  code: z.string().trim().min(1, "Code is required").max(16, "At most 16 characters"),
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
  isDeposit: z.boolean(),
});
type FeeTypeForm = z.infer<typeof feeTypeSchema>;
const BLANK_FEE_TYPE: FeeTypeForm = { code: "", name: "", isDeposit: false };

/** The add action of a fee select. */
export function AddFeeType({ onCreated, disabled }: { onCreated?: (id: string) => void; disabled?: boolean }) {
  const { data } = useFeeTypes();
  const save = useSaveFeeType();
  return (
    <AddButton permission="waterworks:Master Data:Create" label="Add a fee type" disabled={disabled}
      dialog={({ open, close }) => (
        <EditModal<FeeTypeForm> open={open} title="Add fee type" schema={feeTypeSchema} initial={BLANK_FEE_TYPE} saving={save.isPending} onClose={close}
          onSave={async (values) => {
            const sortOrder = Math.max(0, ...(data ?? []).map((f) => f.sortOrder)) + 1;
            const created = (await save.mutateAsync({ id: null, body: { ...values, sortOrder, isActive: true } })) as { id?: string } | undefined;
            if (created?.id) onCreated?.(created.id);
            close();
          }}>
          {(control) => (
            <>
              <TextField control={control} name="code" label="Code" required maxLength={16} />
              <TextField control={control} name="name" label="Name" required maxLength={100} />
              <SwitchField control={control} name="isDeposit" label="A deposit, held for the consumer rather than kept as income" />
            </>
          )}
        </EditModal>
      )} />
  );
}

const brandSchema = z.object({
  code: z.string().trim().min(1, "Code is required").max(16, "At most 16 characters"),
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
});
type BrandForm = z.infer<typeof brandSchema>;
const BLANK_BRAND: BrandForm = { code: "", name: "" };

/** The add action of a meter brand select. */
export function AddMeterBrand({ onCreated, disabled }: { onCreated?: (id: string) => void; disabled?: boolean }) {
  const save = useSaveMeterBrand();
  return (
    <AddButton permission="waterworks:Master Data:Create" label="Add a meter brand" disabled={disabled}
      dialog={({ open, close }) => (
        <EditModal<BrandForm> open={open} title="Add meter brand" schema={brandSchema} initial={BLANK_BRAND} saving={save.isPending} onClose={close}
          onSave={async (values) => {
            const created = (await save.mutateAsync({ id: null, body: { ...values, isActive: true } })) as { id?: string } | undefined;
            if (created?.id) onCreated?.(created.id);
            close();
          }}>
          {(control) => (
            <>
              <TextField control={control} name="code" label="Code" required maxLength={16} />
              <TextField control={control} name="name" label="Name" required maxLength={100} />
            </>
          )}
        </EditModal>
      )} />
  );
}

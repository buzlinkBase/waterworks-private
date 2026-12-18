import { useMemo } from "react";
import { z } from "zod";
import { EditModal } from "@/shared/components/edit-modal";
import { DateField, NumberField, TextField } from "@/shared/components/form-fields";
import { useAddOpeningBalance } from "../hooks/use-consumer-queries";

const schema = z.object({
  date: z.string({ error: "Choose the date" }).min(1, "Choose the date"),
  amount: z.number({ error: "Enter the amount" }).refine((v) => v !== 0, "Can't be zero"),
  description: z.string().trim().max(300, "At most 300 characters").nullable().optional(),
});
type Form = z.infer<typeof schema>;

interface Props { open: boolean; consumerId: string; onClose: () => void }

/** One opening balance entered by hand. Many at once come from the import. */
export function OpeningBalanceModal({ open, consumerId, onClose }: Props) {
  const add = useAddOpeningBalance();
  const today = useMemo(() => new Date().toISOString().slice(0, 10), []);
  const initial: Form = { date: today, amount: 0, description: null };

  return (
    <EditModal<Form>
      open={open} title="Opening balance" schema={schema} initial={initial}
      saving={add.isPending} okText="Add" onClose={onClose}
      onSave={async (values) => {
        await add.mutateAsync({ id: consumerId, body: { date: values.date, amount: values.amount, description: values.description || null } });
        onClose();
      }}
    >
      {(control) => (
        <>
          <DateField control={control} name="date" label="As of" required />
          <NumberField control={control} name="amount" label="Amount" required precision={2} step={10}
            hint="What the consumer owes at that date. Enter a negative amount for a credit." />
          <TextField control={control} name="description" label="Description" maxLength={300} placeholder="Opening balance" />
        </>
      )}
    </EditModal>
  );
}

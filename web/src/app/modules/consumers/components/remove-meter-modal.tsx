import { useMemo } from "react";
import { z } from "zod";
import { EditModal } from "@/shared/components/edit-modal";
import { DateField, NumberField, SwitchField } from "@/shared/components/form-fields";
import { useRemoveMeter } from "@/app/modules/meters/hooks/use-meter-queries";

const schema = z.object({
  toDate: z.string({ error: "Choose the date" }).min(1, "Choose the date"),
  finalReading: z.number().min(0, "Can't be negative").nullable().optional(),
  defective: z.boolean(),
});
type Form = z.infer<typeof schema>;

interface Props { open: boolean; assignmentId: string | null; meterNo: string; onClose: () => void }

/** Takes the meter off the consumer: when, where it stood, and whether it is faulty. */
export function RemoveMeterModal({ open, assignmentId, meterNo, onClose }: Props) {
  const remove = useRemoveMeter();
  const today = useMemo(() => new Date().toISOString().slice(0, 10), []);
  const initial: Form = { toDate: today, finalReading: null, defective: false };

  return (
    <EditModal<Form>
      open={open} title={`Take meter ${meterNo} off`} schema={schema} initial={initial}
      saving={remove.isPending} okText="Take it off" onClose={onClose}
      onSave={async (values) => {
        await remove.mutateAsync({ assignmentId: assignmentId!, body: { toDate: values.toDate, finalReading: values.finalReading ?? null, defective: values.defective } });
        onClose();
      }}
    >
      {(control) => (
        <>
          <DateField control={control} name="toDate" label="Removed on" required />
          <NumberField control={control} name="finalReading" label="Final reading" min={0} precision={3} hint="Where the meter stood when it came off." />
          <SwitchField control={control} name="defective" label="Condition" checkedLabel="Faulty" uncheckedLabel="Working" />
        </>
      )}
    </EditModal>
  );
}

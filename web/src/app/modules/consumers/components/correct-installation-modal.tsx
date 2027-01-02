import { useMemo } from "react";
import { z } from "zod";
import { useCorrectInstallation } from "@/app/modules/meters/hooks/use-meter-queries";
import { EditModal } from "@/shared/components/edit-modal";
import { DateField, NumberField } from "@/shared/components/form-fields";
import type { MeterHistoryItem } from "../models/consumer.model";

const schema = z.object({
  fromDate: z.string({ error: "Choose the date" }).min(1, "Choose the date"),
  initialReading: z.number({ error: "Enter the reading" }).min(0, "Can't be negative"),
});
type Form = z.infer<typeof schema>;

interface Props { meter: MeterHistoryItem | null; onClose: () => void }

/** Corrects an installed date or starting reading that was typed wrong. The API refuses it once a bill or a charge has counted from it. */
export function CorrectInstallationModal({ meter, onClose }: Props) {
  const correct = useCorrectInstallation();
  const reading = meter?.initialReading;
  const date = meter?.fromDate;
  const initial = useMemo(() => ({ fromDate: date, initialReading: reading }), [date, reading]);

  return (
    <EditModal<Form>
      open={meter !== null} title={`Correct the installation of meter ${meter?.meterNo ?? ""}`} schema={schema} initial={initial}
      saving={correct.isPending} onClose={onClose}
      onSave={async (values) => {
        await correct.mutateAsync({ assignmentId: meter!.assignmentId, body: values });
        onClose();
      }}
    >
      {(control) => (
        <>
          <p className="mt-0 text-gray-500">The first bill counts from this reading. Both can be corrected until a bill is posted from it.</p>
          <DateField control={control} name="fromDate" label="Installed on" required />
          <NumberField control={control} name="initialReading" label="Starting reading" required min={0} precision={3} />
        </>
      )}
    </EditModal>
  );
}

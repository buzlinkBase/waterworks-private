import { useMemo } from "react";
import { z } from "zod";
import { Alert } from "antd";
import { EditModal } from "@/shared/components/edit-modal";
import { DateField, NumberField, SelectField } from "@/shared/components/form-fields";
import { useMeters } from "@/app/modules/meters/hooks/use-meter-queries";
import { useAssignMeter } from "../hooks/use-consumer-queries";

const schema = z.object({
  meterId: z.string({ error: "Choose the meter" }).min(1, "Choose the meter"),
  fromDate: z.string({ error: "Choose the date" }).min(1, "Choose the date"),
  initialReading: z.number({ error: "Enter the reading" }).min(0, "Can't be negative"),
});
type Form = z.infer<typeof schema>;

interface Props { open: boolean; consumerId: string; onClose: () => void }

/** Puts a free meter on the consumer, with the reading it started from. */
export function AssignMeterModal({ open, consumerId, onClose }: Props) {
  const assign = useAssignMeter();
  const { data } = useMeters({ page: 1, pageSize: 100 }, open);
  const free = useMemo(() => (data?.items ?? []).filter((m) => m.consumerId === null && m.state !== "Defective"), [data]);
  const today = useMemo(() => new Date().toISOString().slice(0, 10), []);
  const initial: Form = { meterId: "", fromDate: today, initialReading: 0 };

  return (
    <EditModal<Form>
      open={open} title="Put a meter on this consumer" schema={schema} initial={initial}
      saving={assign.isPending} okText="Put meter" onClose={onClose}
      onSave={async (values) => {
        await assign.mutateAsync({ id: consumerId, body: values });
        onClose();
      }}
    >
      {(control) => (
        <>
          {free.length === 0 && (
            <Alert type="info" showIcon className="mb-3" message="No free meter. Add the meter under Meters first." />
          )}
          <SelectField control={control} name="meterId" label="Meter" required placeholder="Search a meter number"
            options={free.map((m) => ({ value: m.id, label: `${m.meterNo}${m.size ? ` · ${m.size}` : ""}${m.brandName ? ` · ${m.brandName}` : ""}` }))} />
          <DateField control={control} name="fromDate" label="Installed on" required />
          <NumberField control={control} name="initialReading" label="Reading when installed" required min={0} precision={3} />
        </>
      )}
    </EditModal>
  );
}

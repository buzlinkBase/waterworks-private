import { Col, Row } from "antd";
import { EditModal } from "@/shared/components/edit-modal";
import { DateField, TextField } from "@/shared/components/form-fields";
import type { Schedule, ZoneScheduleRow } from "../models/period.model";
import { useSaveSchedule } from "../hooks/use-period-queries";
import { scheduleSchema, type ScheduleFormValues } from "../utils/schedule-form";

interface Props { periodId: string; periodName: string; zone: ZoneScheduleRow | null; onClose: () => void }

const BLANK: ScheduleFormValues = {
  readerName: null, readingFrom: "", readingTo: "", billDate: "", dueDate: "", penaltyDate: "", disconnectionDate: "",
};

const valuesOf = (s: Schedule): ScheduleFormValues => ({
  readerName: s.readerName, readingFrom: s.readingFrom, readingTo: s.readingTo, billDate: s.billDate,
  dueDate: s.dueDate, penaltyDate: s.penaltyDate, disconnectionDate: s.disconnectionDate,
});

/** One zone's calendar for the period: who reads, and the dates of the billing cycle. */
export function ScheduleModal({ periodId, periodName, zone, onClose }: Props) {
  const save = useSaveSchedule(periodId);
  return (
    <EditModal<ScheduleFormValues>
      open={zone !== null} width={640}
      title={zone ? `${zone.zoneName} · ${periodName}` : ""}
      schema={scheduleSchema} initial={zone?.schedule ? valuesOf(zone.schedule) : BLANK}
      saving={save.isPending} onClose={onClose}
      onSave={async (values) => {
        await save.mutateAsync({ zoneId: zone!.zoneId, ...values, readerName: values.readerName?.trim() || null });
        onClose();
      }}
    >
      {(control) => (
        <>
          <TextField control={control} name="readerName" label="Meter reader" maxLength={200} />
          <Row gutter={16}>
            <Col span={12}><DateField control={control} name="readingFrom" label="Reading starts" required /></Col>
            <Col span={12}><DateField control={control} name="readingTo" label="Reading ends" required /></Col>
            <Col span={12}><DateField control={control} name="billDate" label="Bill date" required /></Col>
            <Col span={12}><DateField control={control} name="dueDate" label="Due date" required /></Col>
            <Col span={12}><DateField control={control} name="penaltyDate" label="Penalty date" required hint="The last day to pay without a late charge. A bill paid after it is charged on the next bill." /></Col>
            <Col span={12}><DateField control={control} name="disconnectionDate" label="Disconnection date" required /></Col>
          </Row>
        </>
      )}
    </EditModal>
  );
}

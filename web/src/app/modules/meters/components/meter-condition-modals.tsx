import { Modal, Table, Tag, Typography, message } from "antd";
import { z } from "zod";
import { EditModal } from "@/shared/components/edit-modal";
import { TextField } from "@/shared/components/form-fields";
import { errorText } from "@/app/modules/charges/components/step-modal";
import { formatDate } from "@/shared/utils/format";
import { useMeterHistory, useSetMeterCondition } from "../hooks/use-meter-queries";
import type { MeterConditionLog, MeterListItem, MeterState } from "../models/meter.model";

export const STATE_LABEL: Record<MeterState, string> = { InStock: "In stock", Installed: "Installed", Removed: "Removed", Defective: "Faulty" };
export const STATE_COLOR: Record<MeterState, string> = { InStock: "blue", Installed: "green", Removed: "default", Defective: "red" };

const schema = z.object({ reason: z.string().trim().min(1, "Say why, for the record").max(300, "At most 300 characters") });
type Form = z.infer<typeof schema>;

interface ConditionProps {
  /** The meter and the condition to set; null keeps the dialog closed. */
  target: { meter: MeterListItem; defective: boolean } | null;
  onClose: () => void;
}

/** Asks why a meter is marked faulty or good again. The reason is kept in the meter's history with the person and the time. */
export function ConditionModal({ target, onClose }: ConditionProps) {
  const set = useSetMeterCondition();
  const defective = target?.defective ?? false;
  const good = target?.meter.state === "Removed" ? "Put back in stock" : "Mark as good";
  return (
    <EditModal<Form>
      open={target !== null} title={target ? `${defective ? "Mark faulty" : good}: meter ${target.meter.meterNo}` : ""}
      okText={defective ? "Mark faulty" : good} schema={schema} initial={{ reason: "" }} saving={set.isPending} onClose={onClose}
      onSave={async ({ reason }) => {
        if (!target) return;
        try {
          await set.mutateAsync({ id: target.meter.id, defective, reason });
          void message.success(defective ? `Meter ${target.meter.meterNo} is marked faulty.` : `Meter ${target.meter.meterNo} is back in stock.`);
          onClose();
        } catch (e) {
          void message.error(errorText(e) ?? "The meter could not be changed.");
        }
      }}
    >
      {(control) => (
        <>
          <Typography.Paragraph type="secondary">
            {defective ? "It can't be put on a consumer while it is faulty." : "It goes back in stock and can be put on a consumer again."} This is kept in the meter's history.
          </Typography.Paragraph>
          <TextField control={control} name="reason" label="Reason" required maxLength={300} placeholder={defective ? "e.g. Dial stuck" : "e.g. Repaired, or marked faulty by mistake"} />
        </>
      )}
    </EditModal>
  );
}

/** Every time the meter came off a consumer or was marked faulty or good: who, when, from what to what, and why. */
export function HistoryModal({ meter, onClose }: { meter: MeterListItem | null; onClose: () => void }) {
  const { data, isLoading } = useMeterHistory(meter?.id);
  const tag = (s: MeterState) => <Tag color={STATE_COLOR[s]}>{STATE_LABEL[s]}</Tag>;
  return (
    <Modal open={meter !== null} title={meter ? `History: meter ${meter.meterNo}` : ""} onCancel={onClose} footer={null} width={760} destroyOnHidden>
      <Table<MeterConditionLog>
        size="small" rowKey="id" loading={isLoading} pagination={false} dataSource={data ?? []} locale={{ emptyText: "Nothing yet. It fills in when the meter comes off a consumer, or is marked faulty or good." }}
        columns={[
          { title: "When", dataIndex: "at", width: 150, render: (v: string) => `${formatDate(v)} ${new Date(v.endsWith("Z") ? v : `${v}Z`).toLocaleTimeString([], { hour: "2-digit", minute: "2-digit" })}` },
          { title: "Change", key: "change", width: 190, render: (_, r) => <>{tag(r.from)} → {tag(r.to)}</> },
          { title: "By", dataIndex: "by" },
          { title: "Reason", dataIndex: "reason" },
        ]}
      />
    </Modal>
  );
}

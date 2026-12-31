import { useState } from "react";
import { Alert, DatePicker, Form, Modal } from "antd";
import dayjs from "dayjs";
import { errorText } from "@/app/modules/charges/components/step-modal";
import { useRemoveMeter, useRemoveMeterPreview } from "@/app/modules/meters/hooks/use-meter-queries";
import { useSettled } from "@/shared/hooks/use-settled";
import { useLastReading } from "../hooks/use-last-reading";
import { LastReadingFields, LastUsageCharge } from "./last-usage";

interface Props { open: boolean; assignmentId: string | null; meterNo: string; onClose: () => void }

/** Takes the meter off the consumer. The usage since the last bill is charged now, and priced as the reading is typed. */
export function RemoveMeterModal({ open, assignmentId, meterNo, onClose }: Props) {
  const remove = useRemoveMeter();
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const last = useLastReading();

  const day = on?.format("YYYY-MM-DD") ?? null;
  // The meter's own facts stay on screen while a new reading is being priced or was refused.
  const facts = useRemoveMeterPreview(assignmentId, day, null, open);
  const meter = facts.data;
  const wanted = last.toPrice(meter);
  const asked = useSettled(wanted);
  const priced = useRemoveMeterPreview(assignmentId, day, asked, open);
  const problem = errorText(priced.error) ?? errorText(facts.error);
  const settling = asked !== wanted || priced.isFetching;

  return (
    <Modal open={open} title={`Take meter ${meterNo} off`} okText="Take it off" onCancel={onClose} destroyOnHidden
      afterClose={() => { setOn(null); last.reset(); }}
      okButtonProps={{ disabled: !meter || !!problem || settling || !last.isComplete(meter), loading: remove.isPending }}
      onOk={async () => {
        await remove.mutateAsync({ assignmentId: assignmentId!, body: { toDate: day ?? dayjs().format("YYYY-MM-DD"), ...last.body(meter) } });
        onClose();
      }}>
      {meter?.needsReading !== false && <p className="mt-0 text-gray-500">The usage since the last bill is charged now. The next meter starts from its own reading.</p>}
      <Form layout="vertical">
        <Form.Item label="Removed on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
        <LastReadingFields value={last.value} onChange={last.change} meter={meter} />
      </Form>
      {problem && <Alert type="error" showIcon message={problem} />}
      {!problem && !settling && meter?.needsReading && wanted !== null && priced.data && <LastUsageCharge charge={priced.data} />}
    </Modal>
  );
}

import { useState } from "react";
import { DatePicker, Form, Input, InputNumber, Modal } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import dayjs, { type Dayjs } from "dayjs";
import { useCurrency } from "@/shared/hooks/use-currency";
import { usePromiseLimit, useRecordPromise } from "../hooks/use-disconnection-queries";

/** Records a consumer's promise to pay. The amount starts at what they owe, when it is known. */
export function PromiseModal({ consumer, onClose }: { consumer: { id: string; name: string; owed: number | null } | null; onClose: () => void }) {
  return (
    <Modal open={consumer !== null} title={consumer && `Promise to pay: ${consumer.name}`} footer={null} onCancel={onClose} destroyOnHidden>
      {consumer && <PromiseForm key={consumer.id} consumerId={consumer.id} owed={consumer.owed} onClose={onClose} />}
    </Modal>
  );
}

function PromiseForm({ consumerId, owed, onClose }: { consumerId: string; owed: number | null; onClose: () => void }) {
  const currency = useCurrency();
  const record = useRecordPromise();
  // The API checks it too: if it can't be read here, any day ahead can be tried.
  const { data: limit } = usePromiseLimit();
  const most = limit?.daysAhead;
  const [on, setOn] = useState<Dayjs | null>(null);
  const [amount, setAmount] = useState<number | null>(owed);
  const [note, setNote] = useState("");
  const save = async () => {
    if (!on || !amount) return;
    await record.mutateAsync({ consumerId, promisedOn: on.format("YYYY-MM-DD"), amount, note: note.trim() || null });
    onClose();
  };
  // Saved by the button only: Enter in the date field confirms the date, not the promise.
  return (
    <Form layout="vertical">
      <p className="mt-0 mb-4">They won't be listed for disconnection until this day has passed. Penalties still apply.</p>
      <div className="grid gap-x-3 sm:grid-cols-2">
        <Form.Item label="Will pay by" required extra={most && `At most ${most} ${most === 1 ? "day" : "days"} ahead.`}>
          <DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isBefore(dayjs(), "day") || (!!most && d.isAfter(dayjs().add(most, "day"), "day"))} />
        </Form.Item>
        <Form.Item label="Amount" required>
          <InputNumber className="w-full!" prefix={currency} min={0.01} precision={2} value={amount} onChange={setAmount} />
        </Form.Item>
      </div>
      <Form.Item label="Note">
        <Input.TextArea rows={2} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
      </Form.Item>
      <div className="flex justify-end gap-2">
        <Button onClick={onClose}>Cancel</Button>
        <Button type="primary" onClick={() => void save()} disabled={!on || !amount} loading={record.isPending}>Save the promise</Button>
      </div>
    </Form>
  );
}

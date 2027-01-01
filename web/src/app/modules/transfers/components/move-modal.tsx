import { useState } from "react";
import { Alert, Checkbox, DatePicker, Form, Input, InputNumber, Modal, Radio, Select } from "antd";
import dayjs from "dayjs";
import { errorText } from "@/app/modules/charges/components/step-modal";
import { AddMeter } from "@/app/modules/meters/components/add-meter";
import { useFreeMeters } from "@/app/modules/meters/hooks/use-meter-queries";
import { WithAdd } from "@/shared/components/with-add";
import { useCurrency } from "@/shared/hooks/use-currency";
import { useSettled } from "@/shared/hooks/use-settled";
import { formatMoney, formatReading } from "@/shared/utils/format";
import { useMovePreview, useMoveTransfer } from "../hooks/use-transfer-queries";
import type { Transfer } from "../models/transfer.model";

/** Record that the crew moved the connection. The usage at the old place is priced as the reading is typed. */
export function MoveModal({ transfer: t, open, onClose }: { transfer: Transfer; open: boolean; onClose: () => void }) {
  const currency = useCurrency();
  const move = useMoveTransfer();
  const free = useFreeMeters(open);
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const [otherMeter, setOtherMeter] = useState(false);
  const [reading, setReading] = useState<number | null>(null);
  const [unreadable, setUnreadable] = useState(false);
  const [why, setWhy] = useState("");
  const [newMeterId, setNewMeterId] = useState<string | null>(null);
  const [newReading, setNewReading] = useState<number | null>(0);
  const [defective, setDefective] = useState(false);
  const [notes, setNotes] = useState("");

  const day = on?.format("YYYY-MM-DD") ?? null;
  const asked = useSettled(unreadable ? null : reading);
  const priced = useMovePreview(t.id, day, asked, otherMeter, open);
  // The meter's own facts stay on screen while a new reading is being priced or was refused.
  const facts = useMovePreview(t.id, day, null, otherMeter, open);
  const meter = facts.data;
  const problem = errorText(priced.error) ?? errorText(facts.error);
  const settling = !unreadable && (asked !== reading || priced.isFetching);
  const charges = meter?.chargesUsage ?? false;
  const blocked = (meter?.blockers.length ?? 0) > 0;
  const ready = !!meter && !blocked && !problem && !settling && (!charges || (unreadable ? !!why.trim() : reading !== null)) && (!otherMeter || (!!newMeterId && newReading !== null));
  const reset = () => { setOn(null); setOtherMeter(false); setReading(null); setUnreadable(false); setWhy(""); setNewMeterId(null); setNewReading(0); setDefective(false); setNotes(""); free.reset(); };

  return (
    <Modal open={open} title={`Move ${t.consumerName}`} okText="Record the move" onCancel={onClose} afterClose={reset} destroyOnHidden
      okButtonProps={{ disabled: !ready, loading: move.isPending }}
      onOk={async () => {
        await move.mutateAsync({ id: t.id, body: {
          on: day, reading: unreadable ? null : reading, unreadableReason: charges && unreadable ? why.trim() : null,
          newMeterId: otherMeter ? newMeterId : null, newMeterReading: otherMeter ? (newReading ?? 0) : 0, oldMeterDefective: otherMeter && defective, notes: notes.trim() || null,
        } });
        onClose();
      }}>
      <p className="mt-0 text-gray-500">
        {t.kind === "NewSite" ? `Record this once the connection is at ${t.toAddress}. The account gets that address and route ${t.toRouteName}.` : "Record this once the connection has been moved. The address and route stay the same."}
      </p>
      {blocked && <Alert className="mb-4" type="error" showIcon message={meter!.blockers.join(" ")} />}
      <Form layout="vertical">
        <Form.Item label="Moved on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day") || (!!t.wantedOn && d.isBefore(dayjs(t.wantedOn), "day"))} /></Form.Item>
        <Form.Item label="Meter at the new place">
          <Radio.Group optionType="button" value={otherMeter} onChange={(e) => setOtherMeter(e.target.value as boolean)}
            options={[{ value: false, label: meter?.meterNo ? `Same meter (${meter.meterNo})` : "No change" }, { value: true, label: "Another meter" }]} />
        </Form.Item>
        {meter?.meterNo && (
          <>
            <Form.Item label={`Reading of ${meter.meterNo} at the old place`} required={charges && !unreadable}
              extra={`Last reading ${formatReading(meter.lastReading)}. ${charges ? `Billed up to ${formatReading(meter.billedUpTo)}. The usage since then is charged now.` : "Optional. The next bill covers the whole month."}`}>
              <InputNumber className="w-full!" min={0} precision={3} disabled={unreadable} value={reading} onChange={setReading} />
            </Form.Item>
            {charges && <Form.Item><Checkbox checked={unreadable} onChange={(e) => setUnreadable(e.target.checked)}>The meter could not be read</Checkbox></Form.Item>}
            {charges && unreadable && <Form.Item label="Why" required extra="The usage is charged up to the last reading on file."><Input maxLength={200} value={why} onChange={(e) => setWhy(e.target.value)} /></Form.Item>}
          </>
        )}
        {otherMeter && (
          <>
            <Form.Item label="New meter from stock" required>
              <WithAdd add={<AddMeter onCreated={setNewMeterId} />}>
                <Select showSearch optionFilterProp="label" value={newMeterId ?? undefined} onChange={setNewMeterId} options={free.options} onSearch={free.onSearch}
                  loading={free.isLoading} notFoundContent="No free meter found. Add one first." />
              </WithAdd>
            </Form.Item>
            <Form.Item label="Its reading when installed" required><InputNumber className="w-full!" min={0} precision={3} value={newReading} onChange={setNewReading} /></Form.Item>
            {meter?.meterNo && <Form.Item><Checkbox checked={defective} onChange={(e) => setDefective(e.target.checked)}>{meter.meterNo} is faulty (keep it out of stock)</Checkbox></Form.Item>}
          </>
        )}
        <Form.Item label="Note"><Input.TextArea rows={2} maxLength={500} value={notes} onChange={(e) => setNotes(e.target.value)} /></Form.Item>
      </Form>
      {problem && <Alert type="error" showIcon message={problem} />}
      {!problem && !settling && charges && (unreadable || reading !== null) && priced.data && (
        <Alert type="info" message={priced.data.amount > 0 ? `Last usage at the old place: ${formatReading(priced.data.usage)} m³, ${formatMoney(priced.data.amount, currency)}` : "No water used since the last bill. Nothing is charged."}
          description={priced.data.amount > 0 && priced.data.lines.map((l, i) => <div key={i} className="flex justify-between gap-4"><span>{l.description}</span><span>{formatMoney(l.amount, currency)}</span></div>)} />
      )}
    </Modal>
  );
}

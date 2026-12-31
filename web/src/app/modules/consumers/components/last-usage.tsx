import { Alert, Checkbox, Form, Input, InputNumber } from "antd";
import type { RemoveMeterPreview } from "@/app/modules/meters/models/meter.model";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney, formatReading } from "@/shared/utils/format";
import type { LastReading } from "../hooks/use-last-reading";

/** The final reading of a meter that comes off, or why there is none, and whether it is faulty. */
export function LastReadingFields({ value, onChange, meter }: { value: LastReading; onChange: (part: Partial<LastReading>) => void; meter: RemoveMeterPreview | null | undefined }) {
  const needsReading = meter?.needsReading ?? true;
  return (
    <>
      <Form.Item label="Final reading" required={needsReading && !value.unreadable}
        extra={meter && (needsReading ? `Last reading ${formatReading(meter.lastReading)}. Billed up to ${formatReading(meter.billedUpTo)}.` : "Optional. This consumer pays a flat rate.")}>
        <InputNumber className="w-full!" min={0} precision={3} disabled={value.unreadable} value={value.reading} onChange={(reading) => onChange({ reading })} />
      </Form.Item>
      {needsReading && <Form.Item><Checkbox checked={value.unreadable} onChange={(e) => onChange({ unreadable: e.target.checked })}>The meter could not be read</Checkbox></Form.Item>}
      {needsReading && value.unreadable && (
        <Form.Item label="Why" required extra="The usage is charged up to the last reading on file. Use this too when a faulty meter shows a wrong reading.">
          <Input maxLength={200} value={value.why} onChange={(e) => onChange({ why: e.target.value })} />
        </Form.Item>
      )}
      <Form.Item><Checkbox checked={value.defective} onChange={(e) => onChange({ defective: e.target.checked })}>The meter is faulty (keep it out of stock)</Checkbox></Form.Item>
    </>
  );
}

/** What the last usage costs, line by line. */
export function LastUsageCharge({ charge }: { charge: RemoveMeterPreview }) {
  const currency = useCurrency();
  if (charge.amount <= 0) return <Alert type="info" message="No water used since the last bill. Nothing is charged." />;
  return (
    <Alert type="info" message={`Last usage: ${formatReading(charge.usage)} m³, ${formatMoney(charge.amount, currency)}`}
      description={charge.lines.map((l, i) => <div key={i} className="flex justify-between gap-4"><span>{l.description}</span><span>{formatMoney(l.amount, currency)}</span></div>)} />
  );
}

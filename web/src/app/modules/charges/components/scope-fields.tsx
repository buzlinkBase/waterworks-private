import { DatePicker, Form, InputNumber, Select } from "antd";
import dayjs from "dayjs";
import { AddClassification } from "@/app/modules/master-data/components/add-config";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { WithAdd } from "@/shared/components/with-add";

interface Value { classificationId?: string | null; effectiveFrom: string | null; effectiveTo: string | null; sortOrder: number }
interface Props<T extends Value> { value: T; onChange: (patch: Partial<T>) => void; withClassification?: boolean; orderHint: string }

/** When a charge is in force, who it is for, and where it sits in the list: the same three questions for every kind. */
export function ScopeFields<T extends Value>({ value, onChange, withClassification = true, orderHint }: Props<T>) {
  const { data: classifications } = useClassifications();
  const date = (v: string | null) => (v ? dayjs(v) : null);
  const patch = (p: Partial<Value>) => onChange(p as Partial<T>);
  return (
    <>
      {withClassification && (
        <Form.Item label="Who pays it" extra="Leave empty for every consumer.">
          <WithAdd add={<AddClassification onCreated={(id) => patch({ classificationId: id })} />}>
            <Select allowClear placeholder="Every consumer" value={value.classificationId ?? undefined} onChange={(v) => patch({ classificationId: v ?? null })}
              options={(classifications ?? []).map((c) => ({ value: c.id, label: c.name }))} />
          </WithAdd>
        </Form.Item>
      )}
      <div className="grid gap-3 sm:grid-cols-2">
        <Form.Item label="In force from" extra="Empty: from the beginning.">
          <DatePicker className="w-full" value={date(value.effectiveFrom)} onChange={(d) => patch({ effectiveFrom: d ? d.format("YYYY-MM-DD") : null })} />
        </Form.Item>
        <Form.Item label="In force until" extra="Empty: until you change it.">
          <DatePicker className="w-full" value={date(value.effectiveTo)} onChange={(d) => patch({ effectiveTo: d ? d.format("YYYY-MM-DD") : null })} />
        </Form.Item>
      </div>
      <Form.Item label="Order" extra={orderHint}>
        <InputNumber className="w-32" min={0} max={999} precision={0} value={value.sortOrder} onChange={(v) => patch({ sortOrder: v ?? 0 })} />
      </Form.Item>
    </>
  );
}

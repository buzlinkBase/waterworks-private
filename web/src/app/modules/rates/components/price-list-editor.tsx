import { Button, Card, Form, Input, InputNumber, Select, Table, Typography } from "antd";
import { DeleteOutlined, PlusOutlined } from "@ant-design/icons";
import { Controller, useFieldArray, useWatch, type Control, type UseFormTrigger } from "react-hook-form";
import type { ClassificationDto } from "@/app/modules/master-data/models/master-data.model";
import type { RateFormValues } from "../utils/rate-form";

interface Props {
  control: Control<RateFormValues>;
  trigger: UseFormTrigger<RateFormValues>;
  index: number;
  classifications: ClassificationDto[];
  readOnly: boolean;
  onRemove: () => void;
  canRemove: boolean;
}

/** One classification's price list: tiers from the first to the one with no limit. */
export function PriceListEditor({ control, trigger, index, classifications, readOnly, onRemove, canRemove }: Props) {
  const { fields, insert, remove } = useFieldArray({ control, name: `lists.${index}.tiers` });
  const tiers = useWatch({ control, name: `lists.${index}.tiers` });
  const last = fields.length - 1;

  return (
    <Card
      size="small" className="mb-4"
      title={
        <div className="flex flex-wrap items-center gap-2">
          <Controller control={control} name={`lists.${index}.classificationId`} render={({ field, fieldState }) => (
            <Form.Item className="m-0" validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
              <Select
                {...field} value={field.value || undefined} disabled={readOnly} placeholder="Classification" className="w-48"
                options={classifications.map((c) => ({ value: c.id, label: c.name }))}
              />
            </Form.Item>
          )} />
          <Controller control={control} name={`lists.${index}.meterSize`} render={({ field, fieldState }) => (
            <Form.Item className="m-0" validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
              <Input
                value={field.value ?? ""} onChange={(e) => field.onChange(e.target.value || null)} disabled={readOnly}
                placeholder="Any meter size" maxLength={16} className="w-40"
              />
            </Form.Item>
          )} />
        </div>
      }
      extra={!readOnly && canRemove && <Button type="text" danger icon={<DeleteOutlined />} onClick={onRemove}>Remove list</Button>}
    >
      <Table
        size="small" pagination={false} rowKey="id" dataSource={fields}
        columns={[
          {
            title: "Consumption up to (m³)", width: 220,
            render: (_, __, i) => i === last
              ? <Typography.Text type="secondary">No limit (and above)</Typography.Text>
              : (
                <Controller control={control} name={`lists.${index}.tiers.${i}.upTo`} render={({ field, fieldState }) => (
                  <Form.Item className="m-0" validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
                    <InputNumber
                      className="w-full" min={0} precision={3} disabled={readOnly} value={field.value}
                      onChange={(v) => { field.onChange(v); void trigger(`lists.${index}.tiers`); }}
                    />
                  </Form.Item>
                )} />
              ),
          },
          {
            title: "Rate per m³", width: 170,
            render: (_, __, i) => (
              <Controller control={control} name={`lists.${index}.tiers.${i}.rate`} render={({ field, fieldState }) => (
                <Form.Item className="m-0" validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
                  <InputNumber className="w-full" min={0} precision={4} disabled={readOnly} value={field.value} onChange={(v) => field.onChange(v ?? 0)} />
                </Form.Item>
              )} />
            ),
          },
          {
            title: "Fixed charge", width: 170,
            render: (_, __, i) => (
              <Controller control={control} name={`lists.${index}.tiers.${i}.fixedAmount`} render={({ field, fieldState }) => (
                <Form.Item className="m-0" validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
                  <InputNumber className="w-full" min={0} precision={2} disabled={readOnly} value={field.value} onChange={(v) => field.onChange(v ?? 0)} />
                </Form.Item>
              )} />
            ),
          },
          {
            title: "", width: 60,
            render: (_, __, i) => !readOnly && i > 0 && i < last && (
              <Button type="text" danger icon={<DeleteOutlined />} aria-label="Remove tier" onClick={() => remove(i)} />
            ),
          },
        ]}
      />
      {!readOnly && (
        <Button
          type="dashed" icon={<PlusOutlined />} className="mt-2"
          onClick={() => insert(Math.max(last, 1), { upTo: (tiers?.[Math.max(last - 1, 0)]?.upTo ?? 0) + 10, rate: 0, fixedAmount: 0 })}
        >
          Add a tier
        </Button>
      )}
    </Card>
  );
}

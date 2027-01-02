import { useState } from "react";
import { Button, Card, Form, Input, InputNumber, Select, Table, Tag, Typography } from "antd";
import { DeleteOutlined, DownOutlined, PlusOutlined, RightOutlined } from "@ant-design/icons";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { Controller, useFieldArray, useFormState, useWatch, type Control, type UseFormTrigger } from "react-hook-form";
import { AddClassification } from "@/app/modules/master-data/components/add-config";
import { WithAdd } from "@/shared/components/with-add";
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
  const { errors } = useFormState({ control, name: `lists.${index}` });
  const hasErrors = !!errors.lists?.[index];
  const classificationId = useWatch({ control, name: `lists.${index}.classificationId` });
  // Collapsed to its summary, except a new blank list, which is there to be filled in.
  const [open, setOpen] = useState(!classificationId);
  const meterSize = useWatch({ control, name: `lists.${index}.meterSize` });
  const classification = classifications.find((c) => c.id === classificationId)?.name;
  const first = tiers?.[0];
  const summary = `${classification ?? "No classification"} · ${meterSize || "any meter size"} · ${fields.length} tier${fields.length === 1 ? "" : "s"}${first ? ` · first up to ${first.upTo ?? "no limit"} m³${first.fixedAmount ? ` for ${first.fixedAmount.toFixed(2)}` : ""}${first.rate || !first.fixedAmount ? ` at ${first.rate} per m³` : ""}` : ""}`;
  const FORM_ITEM = { marginBottom: 0 };

  return (
    <Card
      size="small" className="mb-4"
      styles={{ body: { padding: open ? 16 : 0, display: open ? undefined : "none" } }}
      title={
        <div className="flex flex-wrap items-center gap-3 py-1">
          <Button
            // A locked rate set disables the form, but its lists can still be opened.
            disabled={false}
            type="text" size="small" aria-expanded={open} aria-label={open ? "Collapse this list" : "Expand this list"}
            icon={open ? <DownOutlined /> : <RightOutlined />} onClick={() => setOpen((v) => !v)}
          />
          {!open && (
            <button type="button" className="cursor-pointer border-0 bg-transparent p-0 text-left" onClick={() => setOpen(true)}>
              <Typography.Text strong>{summary}</Typography.Text>
            </button>
          )}
          {hasErrors && <Tag color="error" className="m-0">Needs attention</Tag>}
          <div className={open ? "flex flex-wrap items-center gap-3" : "hidden"}>
          <Controller control={control} name={`lists.${index}.classificationId`} render={({ field, fieldState }) => (
            <Form.Item style={FORM_ITEM} validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
              <div className="w-60">
                <WithAdd add={readOnly ? null : <AddClassification onCreated={(id) => field.onChange(id)} />}>
                  <Select
                    {...field} value={field.value || undefined} disabled={readOnly} placeholder="Classification"
                    options={classifications.map((c) => ({ value: c.id, label: c.name }))}
                  />
                </WithAdd>
              </div>
            </Form.Item>
          )} />
          <Controller control={control} name={`lists.${index}.meterSize`} render={({ field, fieldState }) => (
            <Form.Item style={FORM_ITEM} validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
              <Input
                value={field.value ?? ""} onChange={(e) => field.onChange(e.target.value || null)} disabled={readOnly}
                placeholder="Any meter size" maxLength={16} className="w-40"
              />
            </Form.Item>
          )} />
          </div>
        </div>
      }
      extra={!readOnly && canRemove && <Button type="text" danger icon={<DeleteOutlined />} onClick={onRemove}>Remove list</Button>}
    >
      <Table
        size="small" pagination={false} rowKey="id" dataSource={fields} tableLayout="fixed"
        columns={[
          {
            title: "Consumption up to (m³)", width: "34%",
            render: (_, __, i) => i === last
              ? (
                <Typography.Text type="secondary">
                  {last > 0 && tiers?.[last - 1]?.upTo != null
                    ? <>Above <strong>{Number(tiers[last - 1].upTo).toLocaleString(undefined, { maximumFractionDigits: 3 })}</strong> m³ (no limit)</>
                    : "No limit (and above)"}
                </Typography.Text>
              )
              : (
                <Controller control={control} name={`lists.${index}.tiers.${i}.upTo`} render={({ field, fieldState }) => (
                  <Form.Item style={FORM_ITEM} validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
                    <InputNumber
                      className="w-full" min={0} precision={3} disabled={readOnly} value={field.value}
                      onChange={(v) => { field.onChange(v); void trigger(`lists.${index}.tiers`); }}
                    />
                  </Form.Item>
                )} />
              ),
          },
          {
            title: "Rate per m³", width: "26%",
            render: (_, __, i) => (
              <Controller control={control} name={`lists.${index}.tiers.${i}.rate`} render={({ field, fieldState }) => (
                <Form.Item style={FORM_ITEM} validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
                  <InputNumber className="w-full" min={0} precision={4} disabled={readOnly} value={field.value} onChange={(v) => field.onChange(v ?? 0)} />
                </Form.Item>
              )} />
            ),
          },
          {
            title: "Fixed charge", width: "26%",
            render: (_, __, i) => (
              <Controller control={control} name={`lists.${index}.tiers.${i}.fixedAmount`} render={({ field, fieldState }) => (
                <Form.Item style={FORM_ITEM} validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}>
                  <InputNumber className="w-full" min={0} precision={2} disabled={readOnly} value={field.value} onChange={(v) => field.onChange(v ?? 0)} />
                </Form.Item>
              )} />
            ),
          },
          {
            title: "", width: "14%", align: "center" as const,
            render: (_, __, i) => !readOnly && i > 0 && i < last && (
              <IconAction title="Remove tier" icon={<DeleteOutlined />} danger write onClick={() => remove(i)} />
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

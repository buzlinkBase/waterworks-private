import type { ReactNode } from "react";
import { Checkbox, DatePicker, Form, Input, InputNumber, Select, Switch, Typography, type SelectProps } from "antd";
import dayjs from "dayjs";
import { useController, type Control, type FieldValues, type Path } from "react-hook-form";
import { WithAdd } from "./with-add";

interface BaseProps<T extends FieldValues> {
  control: Control<T>;
  name: Path<T>;
  label?: string;
  required?: boolean;
  hint?: ReactNode;
}

/** Wraps a control with antd's label and the form's error for that field (React Hook Form + Zod). */
function Field<T extends FieldValues>({
  control,
  name,
  label,
  required,
  hint,
  children,
}: BaseProps<T> & { children: (field: { value: unknown; onChange: (v: unknown) => void; onBlur: () => void }) => ReactNode }) {
  const { field, fieldState } = useController({ control, name });
  return (
    <Form.Item
      label={label}
      required={required}
      validateStatus={fieldState.error ? "error" : undefined}
      help={fieldState.error?.message}
      extra={hint}
    >
      {children(field)}
    </Form.Item>
  );
}

export function TextField<T extends FieldValues>(props: BaseProps<T> & { placeholder?: string; maxLength?: number; disabled?: boolean }) {
  return (
    <Field {...props}>
      {(f) => (
        <Input
          value={(f.value as string | null | undefined) ?? ""}
          onChange={(e) => f.onChange(e.target.value)}
          onBlur={f.onBlur}
          placeholder={props.placeholder}
          maxLength={props.maxLength}
          disabled={props.disabled}
        />
      )}
    </Field>
  );
}

export function TextAreaField<T extends FieldValues>(props: BaseProps<T> & { rows?: number; maxLength?: number }) {
  return (
    <Field {...props}>
      {(f) => (
        <Input.TextArea
          value={(f.value as string | null | undefined) ?? ""}
          onChange={(e) => f.onChange(e.target.value)}
          onBlur={f.onBlur}
          rows={props.rows ?? 3}
          maxLength={props.maxLength}
        />
      )}
    </Field>
  );
}

export function NumberField<T extends FieldValues>(
  props: BaseProps<T> & { min?: number; max?: number; precision?: number; step?: number; prefix?: string; placeholder?: string;
    /** False for a value nobody steps through, such as a coordinate: no arrows, and the arrow keys leave it alone. */
    stepper?: boolean;
  },
) {
  return (
    <Field {...props}>
      {(f) => (
        <InputNumber
          className="w-full!"
          value={(f.value as number | null | undefined) ?? null}
          onChange={(v) => f.onChange(v)}
          onBlur={f.onBlur}
          min={props.min}
          max={props.max}
          precision={props.precision}
          step={props.step}
          prefix={props.prefix}
          placeholder={props.placeholder}
          controls={props.stepper ?? true}
          keyboard={props.stepper ?? true}
        />
      )}
    </Field>
  );
}

export function SelectField<T extends FieldValues>(
  props: BaseProps<T> & {
    options: SelectProps["options"]; placeholder?: string; allowClear?: boolean; disabled?: boolean; onSearch?: (text: string) => void;
    /** A "+" beside the select to set up a new entry; `choose` selects it once it exists. */
    renderAdd?: (choose: (id: string) => void) => ReactNode;
  },
) {
  return (
    <Field {...props}>
      {(f) => {
        const select = (
          <Select
            showSearch
            optionFilterProp="label"
            value={(f.value as string | null | undefined) || undefined}
            onChange={(v) => f.onChange(v ?? null)}
            options={props.options}
            onSearch={props.onSearch}
            placeholder={props.placeholder}
            allowClear={props.allowClear}
            disabled={props.disabled}
          />
        );
        return props.renderAdd ? <WithAdd add={props.renderAdd((id) => f.onChange(id))}>{select}</WithAdd> : select;
      }}
    </Field>
  );
}

export function SwitchField<T extends FieldValues>(props: BaseProps<T> & { checkedLabel?: string; uncheckedLabel?: string }) {
  return (
    <Field {...props}>
      {(f) => (
        <Switch
          checked={Boolean(f.value)}
          onChange={(v) => f.onChange(v)}
          checkedChildren={props.checkedLabel ?? "Active"}
          unCheckedChildren={props.uncheckedLabel ?? "Inactive"}
        />
      )}
    </Field>
  );
}

/** A yes/no that reads as a sentence: "Exempt from VAT". With a description it becomes a card, highlighted while ticked. */
export function CheckboxField<T extends FieldValues>({ text, description, ...props }: Omit<BaseProps<T>, "label"> & { text: string; description?: string }) {
  return (
    <Field {...props}>
      {(f) => (
        <Checkbox
          className={description ? `product-option ${f.value ? "is-selected" : ""}` : undefined}
          checked={Boolean(f.value)}
          onChange={(e) => f.onChange(e.target.checked)}
          onBlur={f.onBlur}
        >
          {description ? (
            <>
              <span className="block font-semibold">{text}</span>
              <Typography.Text type="secondary">{description}</Typography.Text>
            </>
          ) : text}
        </Checkbox>
      )}
    </Field>
  );
}

/** A date as "YYYY-MM-DD" (what the API's DateOnly reads), shown with antd's date picker. */
export function DateField<T extends FieldValues>(props: BaseProps<T> & { disabled?: boolean }) {
  return (
    <Field {...props}>
      {(f) => (
        <DatePicker
          className="w-full"
          value={f.value ? dayjs(f.value as string) : null}
          onChange={(d) => f.onChange(d ? d.format("YYYY-MM-DD") : null)}
          onBlur={f.onBlur}
          disabled={props.disabled}
          format="MMM D, YYYY"
        />
      )}
    </Field>
  );
}

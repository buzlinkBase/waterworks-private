import { useEffect, type ReactNode } from "react";
import { Form, Modal } from "antd";
import { zodResolver } from "@hookform/resolvers/zod";
import { useForm, type Control, type DefaultValues, type FieldValues } from "react-hook-form";
import type { ZodType } from "zod";

interface Props<T extends FieldValues> {
  open: boolean;
  title: string;
  schema: ZodType<T>;
  /** Values to start from: the row being edited, or the blank form. Changing it resets the form. */
  initial: DefaultValues<T>;
  saving: boolean;
  onSave: (values: T) => Promise<unknown> | void;
  onClose: () => void;
  children: (control: Control<T>) => ReactNode;
  okText?: string;
  okDisabled?: boolean;
  width?: number;
}

/** A modal with a React Hook Form + Zod form: the one pattern every small "add or edit" dialog uses. */
export function EditModal<T extends FieldValues>({
  open,
  title,
  schema,
  initial,
  saving,
  onSave,
  onClose,
  children,
  okText = "Save",
  okDisabled = false,
  width = 480,
}: Props<T>) {
  const { control, handleSubmit, reset } = useForm<T>({
    resolver: zodResolver(schema as never) as never,
    defaultValues: initial,
  });

  useEffect(() => {
    if (open) reset(initial);
  }, [open, initial, reset]);

  const submit = handleSubmit(async (values) => {
    await onSave(values);
  });

  return (
    <Modal
      open={open}
      title={title}
      onCancel={onClose}
      onOk={() => void submit()}
      okText={okText}
      confirmLoading={saving}
      okButtonProps={{ disabled: okDisabled }}
      destroyOnHidden
      width={width}
      maskClosable={false}
    >
      <Form layout="vertical" onFinish={() => void submit()} className="pt-2">
        {children(control)}
      </Form>
    </Modal>
  );
}

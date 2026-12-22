import { useEffect, useState, type ReactNode } from "react";
import { Alert, Modal, Steps } from "antd";
import { Button } from "@onepunch/ui/components/button/button";

export interface ModalStep { title: string; content: ReactNode; /** False keeps "Next" off until this step is filled in. */ valid?: boolean }

interface Props {
  open: boolean;
  title: string;
  steps: ModalStep[];
  saving: boolean;
  error?: string | null;
  onSave: () => Promise<unknown> | void;
  onClose: () => void;
  width?: number;
}

/** A dialog that walks through a few short steps, so a long form is never faced all at once. */
export function StepModal({ open, title, steps, saving, error, onSave, onClose, width = 640 }: Props) {
  const [current, setCurrent] = useState(0);
  useEffect(() => { if (open) setCurrent(0); }, [open]);

  const last = current === steps.length - 1;
  const step = steps[current];
  return (
    <Modal open={open} title={title} onCancel={onClose} destroyOnHidden maskClosable={false} width={width}
      footer={[
        <Button key="cancel" onClick={onClose}>Cancel</Button>,
        current > 0 && <Button key="back" onClick={() => setCurrent(current - 1)}>Back</Button>,
        last
          ? <Button key="save" type="primary" loading={saving} disabled={steps.some((s) => s.valid === false)} onClick={() => void onSave()}>Save</Button>
          : <Button key="next" type="primary" disabled={step.valid === false} onClick={() => setCurrent(current + 1)}>Next</Button>,
      ]}>
      <Steps size="small" current={current} items={steps.map((s) => ({ title: s.title }))} onChange={(i) => { if (steps.slice(0, i).every((s) => s.valid !== false)) setCurrent(i); }} className="mb-5" />
      {error && <Alert className="mb-3" type="error" showIcon message={error} />}
      {step.content}
    </Modal>
  );
}

/** The message of a failed request, as the API wrote it. */
export function errorText(error: unknown): string | null {
  if (!error) return null;
  // The API's envelope: { message, data: { detail, innerException } } (see the shared error interceptor).
  const e = error as { response?: { data?: { message?: string; data?: { detail?: string; innerException?: string } | string } }; message?: string };
  const body = e.response?.data;
  const problem = typeof body?.data === "string" ? body.data : (body?.data?.innerException ?? body?.data?.detail);
  return problem ?? body?.message ?? e.message ?? "That didn't work.";
}

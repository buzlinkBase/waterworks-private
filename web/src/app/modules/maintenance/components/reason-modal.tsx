import { useState, type ReactNode } from "react";
import { Input, Modal } from "antd";

interface Props {
  open: boolean; title: string; okText: string; loading: boolean; children?: ReactNode; placeholder?: string;
  /** Not a refusal: the button isn't red. */
  plain?: boolean;
  onSave: (reason: string) => Promise<unknown>;
  onClose: () => void;
}

/** Asks for the one sentence a step can't do without. */
export function ReasonModal({ open, title, okText, loading, children, placeholder = "Why? (required)", plain, onSave, onClose }: Props) {
  const [reason, setReason] = useState("");
  return (
    <Modal open={open} title={title} okText={okText} cancelText="Back" onCancel={onClose} afterClose={() => setReason("")} okButtonProps={{ danger: !plain, disabled: !reason.trim(), loading }}
      onOk={async () => { await onSave(reason.trim()); onClose(); }}>
      {children && <p className="mt-0 text-gray-500">{children}</p>}
      <Input.TextArea autoFocus rows={3} maxLength={500} placeholder={placeholder} value={reason} onChange={(e) => setReason(e.target.value)} />
    </Modal>
  );
}

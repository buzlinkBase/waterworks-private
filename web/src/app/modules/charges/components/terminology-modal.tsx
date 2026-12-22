import { useState } from "react";
import { Form, Input, Modal, Alert } from "antd";
import { useSaveTerminology, useTerminology } from "../hooks/use-charge-queries";
import type { Terminology } from "../models/charge.model";
import { errorText } from "./step-modal";

/** The words the location uses for its three kinds of charge. They show in this setup and the lists around it. */
export function TerminologyModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const current = useTerminology();
  const save = useSaveTerminology();
  const [words, setWords] = useState<Terminology | null>(null);
  const value = words ?? current;
  const valid = value.penalty.trim() && value.discount.trim() && value.surcharge.trim();
  const close = () => { setWords(null); onClose(); };

  return (
    <Modal open={open} title="Your words for charges" okText="Save" onCancel={close} destroyOnHidden okButtonProps={{ disabled: !valid, loading: save.isPending }}
      onOk={async () => { await save.mutateAsync(value); close(); }}>
      <Form layout="vertical">
        {save.error && <Alert className="mb-3" type="error" showIcon message={errorText(save.error)} />}
        <Form.Item label="A late-payment charge is called" extra="For example: Penalty, Late fee, Interest."><Input maxLength={40} value={value.penalty} onChange={(e) => setWords({ ...value, penalty: e.target.value })} /></Form.Item>
        <Form.Item label="A reduction is called" extra="For example: Discount, Concession, Subsidy."><Input maxLength={40} value={value.discount} onChange={(e) => setWords({ ...value, discount: e.target.value })} /></Form.Item>
        <Form.Item label="An add-on charge is called" extra="For example: Surcharge, Fee, Add-on."><Input maxLength={40} value={value.surcharge} onChange={(e) => setWords({ ...value, surcharge: e.target.value })} /></Form.Item>
      </Form>
    </Modal>
  );
}

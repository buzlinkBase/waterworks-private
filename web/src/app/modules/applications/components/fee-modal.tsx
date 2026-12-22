import { useEffect, useState } from "react";
import { Form, Input, InputNumber, Modal, Select, Switch } from "antd";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { AddClassification } from "@/app/modules/master-data/components/add-config";
import { WithAdd } from "@/shared/components/with-add";
import { suggestCode } from "@/shared/utils/suggest-code";
import { useSaveFee } from "../hooks/use-application-queries";
import type { Fee } from "../models/application.model";

/** Add or change a fee or deposit of the connection fee schedule. */
export function FeeModal({ open, fee, onClose }: { open: boolean; fee: Fee | null; onClose: () => void }) {
  const save = useSaveFee();
  const { data: classifications } = useClassifications();
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  // The code follows the name until someone types their own; a fee that already has a code keeps it.
  const [codeEdited, setCodeEdited] = useState(false);
  const [amount, setAmount] = useState<number | null>(null);
  const [isDeposit, setIsDeposit] = useState(false);
  const [classificationId, setClassificationId] = useState<string | null>(null);
  const [active, setActive] = useState(true);

  useEffect(() => {
    if (!open) return;
    setCode(fee?.code ?? ""); setCodeEdited(!!fee); setName(fee?.name ?? ""); setAmount(fee?.amount ?? null); setIsDeposit(fee?.isDeposit ?? false);
    setClassificationId(fee?.classificationId ?? null); setActive(fee?.isActive ?? true);
  }, [open, fee]);

  return (
    <Modal open={open} title={fee ? `Change ${fee.name}` : "New fee"} okText="Save" onCancel={onClose} destroyOnHidden
      okButtonProps={{ disabled: !code.trim() || !name.trim() || !(amount && amount > 0), loading: save.isPending }}
      onOk={async () => { await save.mutateAsync({ id: fee?.id, body: { code, name, amount: amount!, isDeposit, classificationId, isActive: active } }); onClose(); }}>
      <Form layout="vertical">
        <div className="grid grid-cols-3 gap-3">
          <Form.Item label="Code" extra="A short unique reference. Filled in from the name; change it if you like."><Input value={code} onChange={(e) => { setCode(e.target.value); setCodeEdited(true); }} maxLength={16} /></Form.Item>
          <Form.Item label="Name" className="col-span-2" extra="What appears on the application and the consumer's bill."><Input value={name} placeholder="Connection fee" onChange={(e) => { setName(e.target.value); if (!codeEdited) setCode(suggestCode(e.target.value)); }} maxLength={100} /></Form.Item>
        </div>
        <Form.Item label="Amount"><InputNumber className="w-full" min={0} precision={2} value={amount} onChange={setAmount} /></Form.Item>
        <Form.Item label="A deposit" extra="Held for the consumer rather than kept as income."><Switch checked={isDeposit} onChange={setIsDeposit} /></Form.Item>
        <Form.Item label="Only for classification" extra="Empty: every applicant.">
          <WithAdd add={<AddClassification onCreated={setClassificationId} />}>
            <Select allowClear value={classificationId ?? undefined} onChange={(v) => setClassificationId(v ?? null)} options={(classifications ?? []).map((c) => ({ value: c.id, label: c.name }))} />
          </WithAdd>
        </Form.Item>
        <Form.Item label="Charged to new applications"><Switch checked={active} onChange={setActive} /></Form.Item>
      </Form>
    </Modal>
  );
}

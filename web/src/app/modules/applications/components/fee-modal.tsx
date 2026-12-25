import { useEffect, useState } from "react";
import { Form, InputNumber, Modal, Select, Switch } from "antd";
import { useClassifications, useFeeTypes } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { AddClassification, AddFeeType } from "@/app/modules/master-data/components/add-config";
import { WithAdd } from "@/shared/components/with-add";
import { useSaveFee } from "../hooks/use-application-queries";
import type { Fee } from "../models/application.model";

/** Add or change a line of the fee schedule: a fee type of the master data, and what it costs. */
export function FeeModal({ open, fee, onClose }: { open: boolean; fee: Fee | null; onClose: () => void }) {
  const save = useSaveFee();
  const { data: feeTypes, isLoading } = useFeeTypes();
  const { data: classifications } = useClassifications();
  const [feeTypeId, setFeeTypeId] = useState<string | null>(null);
  const [amount, setAmount] = useState<number | null>(null);
  const [classificationId, setClassificationId] = useState<string | null>(null);
  const [active, setActive] = useState(true);

  useEffect(() => {
    if (!open) return;
    setFeeTypeId(fee?.feeTypeId ?? null); setAmount(fee?.amount ?? null);
    setClassificationId(fee?.classificationId ?? null); setActive(fee?.isActive ?? true);
  }, [open, fee]);

  const chosen = feeTypes?.find((t) => t.id === feeTypeId);

  return (
    <Modal open={open} title={fee ? `Change ${fee.name}` : "New fee"} okText="Save" onCancel={onClose} destroyOnHidden
      okButtonProps={{ disabled: !feeTypeId || !(amount && amount > 0), loading: save.isPending }}
      onOk={async () => { await save.mutateAsync({ id: fee?.id, body: { feeTypeId: feeTypeId!, amount: amount!, classificationId, isActive: active } }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Fee" extra={chosen?.isDeposit ? "A deposit: held for the consumer rather than kept as income." : "The list is kept under Setup → Master data → Fee types."}>
          <WithAdd add={<AddFeeType onCreated={setFeeTypeId} />}>
            <Select showSearch optionFilterProp="label" placeholder="Choose the fee" loading={isLoading} value={feeTypeId ?? undefined} onChange={setFeeTypeId}
              options={(feeTypes ?? []).filter((t) => t.isActive || t.id === fee?.feeTypeId).map((t) => ({ value: t.id, label: t.name }))} />
          </WithAdd>
        </Form.Item>
        <Form.Item label="Amount"><InputNumber className="w-full!" min={0} precision={2} value={amount} onChange={setAmount} /></Form.Item>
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

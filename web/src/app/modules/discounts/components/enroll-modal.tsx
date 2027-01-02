import { useState } from "react";
import { Checkbox, Form, Input, Modal, Select } from "antd";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { WithAdd } from "@/shared/components/with-add";
import { useDiscountTypes, useEnroll } from "../hooks/use-discount-queries";
import { AddDiscountType } from "./add-discount-type";
import { VatChoice } from "./vat-choice";

/** Take an application: who, which discount, and the documents already shown. */
export function EnrollModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { data: types } = useDiscountTypes();
  const enroll = useEnroll();
  const [consumerId, setConsumerId] = useState<string | null>(null);
  const [typeId, setTypeId] = useState<string | null>(null);
  const [received, setReceived] = useState<string[]>([]);
  const [notes, setNotes] = useState("");
  const [idNumber, setIdNumber] = useState("");
  const [beneficiary, setBeneficiary] = useState("");
  const [vatExempt, setVatExempt] = useState<boolean | null>(null);
  const type = types?.find((t) => t.id === typeId);

  const reset = () => { setConsumerId(null); setTypeId(null); setReceived([]); setNotes(""); setIdNumber(""); setBeneficiary(""); setVatExempt(null); };
  return (
    <Modal open={open} title="New discount application" okText="Submit application" onCancel={onClose} afterClose={reset} destroyOnHidden
      okButtonProps={{ disabled: !consumerId || !typeId || (!!type?.requiresIdNumber && !idNumber.trim()), loading: enroll.isPending }}
      onOk={async () => { await enroll.mutateAsync({ consumerId: consumerId!, discountTypeId: typeId!, documentsReceived: received, notes: notes.trim() || null, idNumber: idNumber.trim() || null, beneficiaryName: beneficiary.trim() || null, vatExempt }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Consumer"><ConsumerSelect addable value={consumerId} onChange={setConsumerId} /></Form.Item>
        <Form.Item label="Discount">
          <WithAdd add={<AddDiscountType />}>
            <Select value={typeId ?? undefined} onChange={(v) => { setTypeId(v); setReceived([]); setVatExempt(null); }}
              options={(types ?? []).filter((t) => t.isActive).map((t) => ({ value: t.id, label: t.name }))} />
          </WithAdd>
        </Form.Item>
        {type && (
          <div className="grid gap-3 sm:grid-cols-2">
            <Form.Item label={type.requiresIdNumber ? "ID number" : "ID number (optional)"} extra={type.legalBasis ? `Under ${type.legalBasis}.` : "From the ID shown, for example the Senior citizen or PWD ID."}>
              <Input maxLength={50} value={idNumber} onChange={(e) => setIdNumber(e.target.value)} />
            </Form.Item>
            <Form.Item label="Discount is for" extra="Empty: the account holder. Fill in when it is for another person in the household.">
              <Input maxLength={200} value={beneficiary} onChange={(e) => setBeneficiary(e.target.value)} />
            </Form.Item>
          </div>
        )}
        {type && <VatChoice byDiscount={!!type.exemptsVat} value={vatExempt} onChange={setVatExempt} />}
        {type && type.requiredDocuments.length > 0 && (
          <Form.Item label="Documents shown so far" extra="The rest can be added later, before approval.">
            <Checkbox.Group className="flex flex-col gap-1" value={received} onChange={(v) => setReceived(v as string[])} options={type.requiredDocuments} />
          </Form.Item>
        )}
        <Form.Item label="Note"><Input.TextArea rows={2} maxLength={500} value={notes} onChange={(e) => setNotes(e.target.value)} /></Form.Item>
      </Form>
    </Modal>
  );
}

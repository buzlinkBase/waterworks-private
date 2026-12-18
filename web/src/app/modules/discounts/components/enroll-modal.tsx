import { useState } from "react";
import { Checkbox, Form, Input, Modal, Select } from "antd";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { useDiscountTypes, useEnroll } from "../hooks/use-discount-queries";

/** Take an application: who, which discount, and the documents already shown. */
export function EnrollModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const { data: types } = useDiscountTypes();
  const enroll = useEnroll();
  const [consumerId, setConsumerId] = useState<string | null>(null);
  const [typeId, setTypeId] = useState<string | null>(null);
  const [received, setReceived] = useState<string[]>([]);
  const [notes, setNotes] = useState("");
  const type = types?.find((t) => t.id === typeId);

  const reset = () => { setConsumerId(null); setTypeId(null); setReceived([]); setNotes(""); };
  return (
    <Modal open={open} title="New discount application" okText="Submit application" onCancel={onClose} afterClose={reset} destroyOnHidden
      okButtonProps={{ disabled: !consumerId || !typeId, loading: enroll.isPending }}
      onOk={async () => { await enroll.mutateAsync({ consumerId: consumerId!, discountTypeId: typeId!, documentsReceived: received, notes: notes.trim() || null }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Consumer"><ConsumerSelect value={consumerId} onChange={setConsumerId} /></Form.Item>
        <Form.Item label="Discount">
          <Select value={typeId ?? undefined} onChange={(v) => { setTypeId(v); setReceived([]); }}
            options={(types ?? []).filter((t) => t.isActive).map((t) => ({ value: t.id, label: t.name }))} />
        </Form.Item>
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

import { useEffect, useState } from "react";
import { Form, Input, InputNumber, Modal, Radio, Select, Switch } from "antd";
import { useSaveType } from "../hooks/use-discount-queries";
import type { DiscountMethod, DiscountType } from "../models/discount.model";

interface Props { open: boolean; type: DiscountType | null; onClose: () => void }

/** Add or change a discount the location gives: how much, up to what consumption, and which documents prove it. */
export function TypeModal({ open, type, onClose }: Props) {
  const save = useSaveType();
  const [code, setCode] = useState("");
  const [name, setName] = useState("");
  const [method, setMethod] = useState<DiscountMethod>("Percent");
  const [value, setValue] = useState<number | null>(null);
  const [max, setMax] = useState<number | null>(null);
  const [documents, setDocuments] = useState<string[]>([]);
  const [months, setMonths] = useState<number | null>(12);
  const [active, setActive] = useState(true);

  useEffect(() => {
    if (!open) return;
    setCode(type?.code ?? ""); setName(type?.name ?? ""); setMethod(type?.method ?? "Percent"); setValue(type?.value ?? null);
    setMax(type?.maxConsumption ?? null); setDocuments(type?.requiredDocuments ?? []); setMonths(type?.validityMonths ?? 12); setActive(type?.isActive ?? true);
  }, [open, type]);

  const valid = code.trim() && name.trim() && (value ?? 0) > 0 && (months ?? 0) >= 1;
  return (
    <Modal open={open} title={type ? `Change ${type.name}` : "New discount"} onCancel={onClose} okText="Save" destroyOnHidden
      okButtonProps={{ disabled: !valid, loading: save.isPending }}
      onOk={async () => {
        await save.mutateAsync({ id: type?.id, body: { code, name, method, value: value!, maxConsumption: max, requiredDocuments: documents, validityMonths: months!, isActive: active } });
        onClose();
      }}>
      <Form layout="vertical">
        <div className="grid grid-cols-3 gap-3">
          <Form.Item label="Code"><Input value={code} onChange={(e) => setCode(e.target.value)} maxLength={16} placeholder="SENIOR" /></Form.Item>
          <Form.Item label="Name" className="col-span-2"><Input value={name} onChange={(e) => setName(e.target.value)} maxLength={100} placeholder="Senior citizen" /></Form.Item>
        </div>
        <Form.Item label="Takes off the water charge">
          <Radio.Group optionType="button" value={method} onChange={(e) => setMethod(e.target.value)} options={[{ value: "Percent", label: "A percentage" }, { value: "Fixed", label: "A fixed amount" }]} />
        </Form.Item>
        <div className="grid grid-cols-2 gap-3">
          <Form.Item label={method === "Percent" ? "Percent" : "Amount"}><InputNumber className="w-full" min={0} max={method === "Percent" ? 100 : undefined} precision={method === "Percent" ? 2 : 2} value={value} onChange={setValue} /></Form.Item>
          <Form.Item label="Only up to (m³)" extra="Empty: any consumption."><InputNumber className="w-full" min={0} precision={3} value={max} onChange={setMax} /></Form.Item>
        </div>
        <Form.Item label="Documents to show" extra="Type a document and press Enter. All must be on file before approval.">
          <Select mode="tags" open={false} value={documents} onChange={setDocuments} tokenSeparators={[","]} />
        </Form.Item>
        <Form.Item label="An approval lasts (months)"><InputNumber className="w-full" min={1} max={120} precision={0} value={months} onChange={setMonths} /></Form.Item>
        <Form.Item label="Given to new applicants"><Switch checked={active} onChange={setActive} /></Form.Item>
      </Form>
    </Modal>
  );
}

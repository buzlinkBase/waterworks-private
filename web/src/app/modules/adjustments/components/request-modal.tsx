import { useState } from "react";
import { Alert, Form, Input, InputNumber, Modal, Radio, Select } from "antd";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useBillOptions, useRequestAdjustment } from "../hooks/use-adjustment-queries";
import { APPLICATION_ONLY_CATEGORIES, CATEGORY_LABEL, type Category, type MemoKind } from "../models/adjustment.model";

/** Ask for a credit or debit memo. It changes nothing until someone else approves it. */
export function RequestModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const currency = useCurrency();
  const request = useRequestAdjustment();
  const [consumerId, setConsumerId] = useState<string | null>(null);
  const [billId, setBillId] = useState<string | null>(null);
  const [kind, setKind] = useState<MemoKind>("Credit");
  const [category, setCategory] = useState<Category>("BillingError");
  const [amount, setAmount] = useState<number | null>(null);
  const [reason, setReason] = useState("");
  const { data: bills } = useBillOptions(consumerId);
  const bill = bills?.find((b) => b.id === billId);
  const tooMuch = kind === "Credit" && bill !== undefined && (amount ?? 0) > bill.creditable;

  const reset = () => { setConsumerId(null); setBillId(null); setKind("Credit"); setCategory("BillingError"); setAmount(null); setReason(""); };
  return (
    <Modal open={open} title="New credit or debit memo" okText="Send for approval" onCancel={onClose} afterClose={reset} destroyOnHidden
      okButtonProps={{ disabled: !consumerId || !(amount && amount > 0) || !reason.trim() || tooMuch, loading: request.isPending }}
      onOk={async () => { await request.mutateAsync({ consumerId: consumerId!, billId, kind, category, amount: amount!, reason: reason.trim() }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Consumer"><ConsumerSelect addable value={consumerId} onChange={(v) => { setConsumerId(v); setBillId(null); }} /></Form.Item>
        <Form.Item label="Kind" extra={kind === "Credit" ? "The consumer will owe less." : "The consumer will owe more."}>
          <Radio.Group optionType="button" value={kind} onChange={(e) => setKind(e.target.value)} options={[{ value: "Credit", label: "Credit memo" }, { value: "Debit", label: "Debit memo" }]} />
        </Form.Item>
        <div className="grid gap-3 sm:grid-cols-2">
          <Form.Item label="Because of"><Select value={category} onChange={setCategory} options={(Object.entries(CATEGORY_LABEL) as [Category, string][]).filter(([value]) => !APPLICATION_ONLY_CATEGORIES.includes(value)).map(([value, label]) => ({ value, label }))} /></Form.Item>
          <Form.Item label="Amount"><InputNumber className="w-full" min={0} precision={2} value={amount} onChange={setAmount} /></Form.Item>
        </div>
        <Form.Item label="About bill (optional)" extra="The bill is never changed; the memo is linked to it.">
          <Select allowClear disabled={!consumerId} value={billId ?? undefined} onChange={(v) => setBillId(v ?? null)} placeholder="Not about a particular bill"
            options={(bills ?? []).map((b) => ({ value: b.id, label: `${b.billNumber} · ${b.periodName} · ${formatMoney(b.currentCharges, currency)}` }))} />
        </Form.Item>
        {tooMuch && <Alert className="mb-3" type="error" showIcon message={`Only ${formatMoney(bill!.creditable, currency)} is left to credit on this bill.`} />}
        <Form.Item label="Reason"><Input.TextArea rows={3} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} placeholder="What happened, and what proves it" /></Form.Item>
      </Form>
    </Modal>
  );
}

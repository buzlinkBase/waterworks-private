import { useEffect, useState } from "react";
import { Form, Input, Modal, Select, Tag, Typography } from "antd";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useDisputableBills, useRaiseDispute, type DisputableBill } from "./dispute.api";

const SEARCH_WAIT_MS = 300;

/** Find the contested bill, choose it from the results and write what is wrong with it. */
export function RecordDisputeModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const raise = useRaiseDispute();
  const [bill, setBill] = useState<string | null>(null);
  const [reason, setReason] = useState("");
  return (
    <Modal open={open} title="Record a dispute" okText="Record" confirmLoading={raise.isPending} onCancel={onClose} destroyOnHidden
      afterClose={() => { setBill(null); setReason(""); }} okButtonProps={{ disabled: !bill || !reason.trim() }}
      onOk={async () => { await raise.mutateAsync({ billId: bill!, reason: reason.trim() }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Bill"><BillSelect value={bill} onChange={setBill} /></Form.Item>
        <Form.Item label="What the consumer contests">
          <Input.TextArea rows={3} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} />
        </Form.Item>
      </Form>
    </Modal>
  );
}

/** Finds a posted bill by its number, or by the consumer's account number or name. */
function BillSelect({ value, onChange }: { value: string | null; onChange: (id: string | null) => void }) {
  const currency = useCurrency();
  const [typed, setTyped] = useState("");
  const [search, setSearch] = useState("");
  const [chosen, setChosen] = useState<DisputableBill | null>(null);
  useEffect(() => {
    const wait = setTimeout(() => setSearch(typed.trim()), SEARCH_WAIT_MS);
    return () => clearTimeout(wait);
  }, [typed]);
  const { data, isFetching } = useDisputableBills(search);
  const found = data ?? [];
  // The chosen bill keeps its label while other results are shown.
  const bills = chosen && value === chosen.id && !typed && !found.some((b) => b.id === chosen.id) ? [chosen, ...found] : found;

  return (
    <Select<string> className="w-full" autoFocus showSearch filterOption={false} allowClear loading={isFetching} value={value ?? undefined}
      placeholder="Search a bill number, account number or name" notFoundContent={isFetching ? "Searching…" : "No posted bill found."}
      onSearch={setTyped} onChange={(id) => { setChosen(bills.find((b) => b.id === id) ?? null); setTyped(""); onChange(id ?? null); }}
      options={bills.map((b) => ({ value: b.id, label: `${b.billNumber} · ${b.consumerName}`, disabled: b.disputed, bill: b }))}
      optionRender={(option) => {
        const b = option.data.bill as DisputableBill;
        return (
          <div className="flex items-start justify-between gap-3 py-0.5">
            <div className="min-w-0">
              <div className="whitespace-normal">{b.billNumber} · {b.consumerName}</div>
              <Typography.Text type="secondary" className="text-xs">Account {b.accountNo} · {b.periodName}</Typography.Text>
            </div>
            {b.disputed ? <Tag className="m-0" color="orange">Already disputed</Tag> : <span>{formatMoney(b.totalDue, currency)}</span>}
          </div>
        );
      }} />
  );
}

import { useState } from "react";
import { Alert, Descriptions, Form, Input, InputNumber, Modal, Radio } from "antd";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { BillLink } from "@/app/modules/billing/components/bill-link";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useCloseDispute, useCorrectDispute, type Dispute } from "./dispute.api";
import { memoFor, type Outcome } from "./dispute-outcome";

const OUTCOMES: { value: Outcome; label: string }[] = [
  { value: "Correct", label: "The bill is correct" },
  { value: "TooMuch", label: "Billed too much (credit memo)" },
  { value: "TooLittle", label: "Billed too little (debit memo)" },
  { value: "Withdrawn", label: "The consumer withdrew it" },
];

/** Settle a dispute: close it with a note, or ask for the memo that corrects the bill. */
export function ResolveDisputeModal({ dispute, onClose }: { dispute: Dispute; onClose: () => void }) {
  const currency = useCurrency();
  const canRequestMemo = useHasPermission("waterworks:Adjustment:Request");
  const close = useCloseDispute();
  const correct = useCorrectDispute();
  const [outcome, setOutcome] = useState<Outcome>("Correct");
  const [correctAmount, setCorrectAmount] = useState<number | null>(null);
  const [note, setNote] = useState("");

  const needsMemo = outcome === "TooMuch" || outcome === "TooLittle";
  const memo = needsMemo && correctAmount !== null ? memoFor(outcome, dispute.correctedCharges, correctAmount) : null;
  const ready = note.trim() !== "" && (!needsMemo || memo?.valid === true);

  const save = async () => {
    if (outcome === "TooMuch" || outcome === "TooLittle")
      await correct.mutateAsync({ id: dispute.id, kind: outcome === "TooMuch" ? "Credit" : "Debit", correctAmount: correctAmount!, reason: note.trim() });
    else await close.mutateAsync({ id: dispute.id, outcome: note.trim(), withdrawn: outcome === "Withdrawn" });
    onClose();
  };

  return (
    <Modal open title="Resolve the dispute" okText={needsMemo ? "Send for approval" : "Close the dispute"} onCancel={onClose}
      confirmLoading={close.isPending || correct.isPending} okButtonProps={{ disabled: !ready }} onOk={save}>
      <Descriptions size="small" column={1} className="mb-3">
        <Descriptions.Item label="Bill"><BillLink billId={dispute.billId}>{dispute.billNumber}</BillLink></Descriptions.Item>
        <Descriptions.Item label="Consumer">{dispute.accountNo} · {dispute.consumerName}</Descriptions.Item>
        <Descriptions.Item label="Contested">{dispute.reason}</Descriptions.Item>
        <Descriptions.Item label="Charges on this bill">{formatMoney(dispute.correctedCharges, currency)}</Descriptions.Item>
      </Descriptions>
      <Form layout="vertical">
        <Form.Item label="Outcome" extra={canRequestMemo ? undefined : "You can't ask for a memo, so someone who can must correct a wrong bill."}>
          <Radio.Group className="flex flex-col gap-2" value={outcome} onChange={(e) => setOutcome(e.target.value as Outcome)}
            options={OUTCOMES.map((o) => ({ ...o, disabled: !canRequestMemo && (o.value === "TooMuch" || o.value === "TooLittle") }))} />
        </Form.Item>
        {needsMemo && (
          <Form.Item label="Correct charges" extra="What this bill's own charges should have been, without any previous balance.">
            <InputNumber className="w-full" min={0} precision={2} value={correctAmount} onChange={setCorrectAmount} />
          </Form.Item>
        )}
        {memo && (memo.valid
          ? <Alert className="mb-3" type="info" showIcon title={`${memo.kind} memo of ${formatMoney(memo.amount, currency)}. The dispute stays open until it is approved.`} />
          : <Alert className="mb-3" type="error" showIcon title={`Enter an amount ${memo.kind === "Credit" ? "lower" : "higher"} than ${formatMoney(dispute.correctedCharges, currency)}.`} />)}
        <Form.Item label={needsMemo ? "Reason for the memo" : "Note"}>
          <Input.TextArea rows={3} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} placeholder="What you found, and what proves it" />
        </Form.Item>
      </Form>
    </Modal>
  );
}

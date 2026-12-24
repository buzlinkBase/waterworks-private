import { useState } from "react";
import { Modal, Input } from "antd";
import { formatMoney } from "@/shared/utils/format";
import { useCurrency } from "@/shared/hooks/use-currency";
import { useReverse } from "../hooks/use-cashiering-queries";
import type { Payment } from "../models/cashiering.model";

/** Cancel a payment: the receipt stays, marked cancelled, and the money goes back out of the cashier's drawer. */
export function ReverseModal({ payment, onClose }: { payment: Payment | null; onClose: () => void }) {
  const currency = useCurrency();
  const reverse = useReverse();
  const [reason, setReason] = useState("");
  return (
    <Modal open={!!payment} title={payment ? `Reverse ${payment.isBiller ? "" : "OR "}${payment.receiptNumber}` : ""} onCancel={onClose} okText="Reverse payment" okButtonProps={{ danger: true, disabled: !reason.trim(), loading: reverse.isPending }}
      afterClose={() => setReason("")}
      onOk={async () => { await reverse.mutateAsync({ id: payment!.id, reason: reason.trim() }); onClose(); }}>
      {payment && <p>{formatMoney(payment.amount, currency)} from {payment.consumerName} will be taken back and the bills it paid will be unpaid again. {payment.isBiller
        ? `Your drawer is not touched. ${payment.channelName} reference ${payment.reference} can then be uploaded again, for the right account.`
        : "This needs your open session: a cash refund comes out of your drawer."}</p>}
      <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Why is it being reversed? (required)" value={reason} onChange={(e) => setReason(e.target.value)} />
    </Modal>
  );
}

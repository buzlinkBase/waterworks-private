import { useState } from "react";
import { Modal, Input } from "antd";
import { formatMoney } from "@/shared/utils/format";
import { useCurrency } from "@/shared/hooks/use-currency";
import { useUndoReversal } from "../hooks/use-cashiering-queries";
import type { Payment } from "../models/cashiering.model";

/** Take back a reversal made by mistake: the payment counts again, under the same receipt and date. */
export function UndoReversalModal({ payment, onClose }: { payment: Payment | null; onClose: () => void }) {
  const currency = useCurrency();
  const undo = useUndoReversal();
  const [reason, setReason] = useState("");
  return (
    <Modal open={!!payment} title={payment ? `Undo the reversal of ${payment.isBiller ? "" : "OR "}${payment.receiptNumber}` : ""} onCancel={onClose} okText="Undo reversal" okButtonProps={{ disabled: !reason.trim(), loading: undo.isPending }}
      afterClose={() => setReason("")}
      onOk={async () => { await undo.mutateAsync({ id: payment!.id, reason: reason.trim() }); onClose(); }}>
      {payment && (
        <>
          {payment.reversalReason && <p>Reversed because: {payment.reversalReason}</p>}
          <p>{formatMoney(payment.amount, currency)} from {payment.consumerName} will count as paid again, on its original date. {payment.isCash
            ? "The cash goes back into the drawer it was refunded from, so only undo this if the money was not handed back."
            : "No drawer is touched."} If the payment was entered again since, don't undo this: it would count twice.</p>
        </>
      )}
      <Input.TextArea autoFocus rows={3} maxLength={200} placeholder="Why is the reversal being undone? (required)" value={reason} onChange={(e) => setReason(e.target.value)} />
    </Modal>
  );
}

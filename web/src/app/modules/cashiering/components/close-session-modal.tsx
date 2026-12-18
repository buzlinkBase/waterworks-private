import { useState } from "react";
import { Alert, Descriptions, InputNumber, Input, Modal } from "antd";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useCloseSession } from "../hooks/use-cashiering-queries";
import type { Session } from "../models/cashiering.model";

interface Props { session: Session; open: boolean; onClose: () => void }

/** Count the drawer and close: the difference from what it should hold must be explained. */
export function CloseSessionModal({ session, open, onClose }: Props) {
  const currency = useCurrency();
  const close = useCloseSession();
  const [counted, setCounted] = useState<number | null>(null);
  const [notes, setNotes] = useState("");
  const variance = counted === null ? null : Math.round((counted - session.expectedCash) * 100) / 100;

  return (
    <Modal title="Close your session" open={open} onCancel={onClose} okText="Close session" destroyOnHidden
      okButtonProps={{ disabled: counted === null || (variance !== 0 && !notes.trim()), loading: close.isPending }}
      onOk={async () => { await close.mutateAsync({ countedCash: counted!, notes: notes.trim() || null }); onClose(); }}>
      <Descriptions size="small" column={1} className="mb-3" items={[
        { key: "f", label: "Opening float", children: formatMoney(session.openingFloat, currency) },
        { key: "c", label: "Cash received", children: formatMoney(session.cashCollected, currency) },
        { key: "r", label: "Cash refunded", children: formatMoney(session.cashReversed, currency) },
        { key: "e", label: "Should be in the drawer", children: <strong>{formatMoney(session.expectedCash, currency)}</strong> },
      ]} />
      <div className="mb-3">
        <div className="mb-1">Cash you counted</div>
        <InputNumber autoFocus className="w-full" min={0} precision={2} value={counted} onChange={setCounted} />
      </div>
      {variance !== null && variance !== 0 && (
        <Alert className="mb-3" type="warning" showIcon
          message={`${variance < 0 ? "Short" : "Over"} by ${formatMoney(Math.abs(variance), currency)}. Say why before closing.`} />
      )}
      <Input.TextArea rows={2} maxLength={500} placeholder={variance ? "Why the count differs (required)" : "Note (optional)"} value={notes} onChange={(e) => setNotes(e.target.value)} />
    </Modal>
  );
}

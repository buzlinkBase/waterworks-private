import { useState } from "react";
import { Alert, Form, Input, Modal, Typography, notification } from "antd";
import { useRemoveBill } from "../hooks/use-billing-queries";
import type { BillDetail, BillListItem } from "../models/billing.model";

export type RemovableBill = Pick<BillListItem | BillDetail, "id" | "billNumber" | "consumerName" | "state">;
interface Props { bill: RemovableBill; onClose: () => void }

/** Takes one bill out of its run. Asks why once the bill was posted. Mount it per bill, so each starts with an empty reason. */
export function RemoveBillModal({ bill, onClose }: Props) {
  const remove = useRemoveBill();
  const [reason, setReason] = useState("");
  const final = bill.state !== "Draft";

  const submit = async () => {
    await remove.mutateAsync({ billId: bill.id, reason: reason.trim() || null });
    notification.success({ message: `The bill of ${bill.consumerName} was removed.` });
    onClose();
  };

  return (
    <Modal open title={`Remove the bill of ${bill.consumerName}?`} okText="Remove bill" onCancel={onClose} onOk={() => void submit()}
      okButtonProps={{ danger: true, disabled: final && !reason.trim() }} confirmLoading={remove.isPending}>
      <Typography.Paragraph>
        {final
          ? `Bill ${bill.billNumber} is cancelled in the consumer's ledger. The other bills of this run stay.`
          : "This draft is deleted. Nothing was charged yet, and the other bills of this run stay."}
      </Typography.Paragraph>
      <Typography.Paragraph type="secondary">
        Make again bills this consumer again, as long as the account is active and its reading is approved.
      </Typography.Paragraph>
      {final && (
        <>
          {bill.state === "Released" && <Alert className="mb-4!" type="warning" showIcon title="This bill was released. Take back any printed copy." />}
          <Form layout="vertical">
            <Form.Item label="Reason" required extra="Shown on the consumer's ledger.">
              <Input value={reason} maxLength={150} placeholder="e.g. Wrong reading" onChange={(e) => setReason(e.target.value)} />
            </Form.Item>
          </Form>
        </>
      )}
    </Modal>
  );
}

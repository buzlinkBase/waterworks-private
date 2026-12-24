import { useState } from "react";
import { Alert, Form, Input, Modal, Typography } from "antd";
import { useNavigate } from "@tanstack/react-router";
import { useRemoveRun } from "../hooks/use-billing-queries";
import type { RunSummary } from "../models/billing.model";

interface Props { run: RunSummary; open: boolean; onClose: () => void }

/** Takes a bill run back so the month can be billed again. Asks why once any bill was posted. */
export function RemoveRunModal({ run, open, onClose }: Props) {
  const navigate = useNavigate();
  const remove = useRemoveRun();
  const [reason, setReason] = useState("");
  const final = run.posted + run.released;

  const submit = async () => {
    const result = await remove.mutateAsync({ runId: run.id, reason: reason.trim() || null });
    onClose();
    setReason("");
    const removed = `${result.removed.toLocaleString()} bill${result.removed === 1 ? "" : "s"} removed`;
    if (result.runRemoved) {
      Modal.success({ title: removed, content: "Correct the readings or rates, then make the bills again from the Billing cycle." });
      await navigate({ to: "/billing/cycle" });
      return;
    }
    Modal.warning({
      title: `${removed}, ${result.kept.length.toLocaleString()} kept`, width: 640,
      content: (
        <ul className="max-h-80 overflow-auto pl-4">
          {result.kept.map((b) => <li key={b.billNumber}>{b.consumerName} ({b.billNumber}): {b.reason}</li>)}
        </ul>
      ),
    });
  };

  return (
    <Modal open={open} title={`Remove the ${run.periodName} bill run?`} okText="Remove run" onCancel={onClose} onOk={() => void submit()}
      okButtonProps={{ danger: true, disabled: final > 0 && !reason.trim() }} confirmLoading={remove.isPending}>
      <Typography.Paragraph>
        {final > 0
          ? `${final.toLocaleString()} posted bill${final === 1 ? " is" : "s are"} cancelled in the consumers' ledgers, and the month can then be billed again with new bill numbers.`
          : "Its draft bills are deleted. Nothing was charged yet."}
      </Typography.Paragraph>
      {final > 0 && (
        <>
          <Alert className="mb-4!" type="warning" showIcon
            title={run.released > 0 ? "These bills were released. Take back any printed copies." : "Bills that were already paid or corrected stay."}
            description={run.released > 0 ? "Bills that were already paid or corrected stay." : undefined} />
          <Form layout="vertical">
            <Form.Item label="Reason" required extra="Shown on each consumer's ledger.">
              <Input value={reason} maxLength={150} placeholder="e.g. Wrong rate used" onChange={(e) => setReason(e.target.value)} />
            </Form.Item>
          </Form>
        </>
      )}
    </Modal>
  );
}

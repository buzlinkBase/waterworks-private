import { useState } from "react";
import { Input, Modal, Tooltip } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import type { ApprovalInfo } from "../models/approval.model";

interface Props {
  approval: ApprovalInfo | null | undefined;
  loading?: boolean;
  /** The note is asked here when the step needs one, unless the caller has its own approval form. */
  onApprove: (note: string | null) => void;
  ownForm?: boolean;
  onReject: () => void;
}

/** Approve and Reject, shown only to whom the location's workflow lets decide; others see who it waits for. */
export function DecisionButtons({ approval, loading, onApprove, ownForm, onReject }: Props) {
  const [asking, setAsking] = useState(false);
  const [note, setNote] = useState("");
  if (!approval) return null;
  const waiting = approval.waitingFor.join(", ");
  return (
    <span className="inline-flex flex-wrap items-center gap-2">
      {approval.canDecide && (
        <Tooltip title={approval.isOverride ? "You are not an approver of this step: you decide it as Owner or Admin." : undefined}>
          <Button size="small" type="primary" loading={loading} onClick={() => (approval.noteRequired && !ownForm ? setAsking(true) : onApprove(null))}>
            {approval.isOverride ? "Approve as Owner/Admin" : "Approve"}
          </Button>
        </Tooltip>
      )}
      {approval.canDecline && <Button size="small" danger onClick={onReject}>Reject</Button>}
      {!approval.canDecide && waiting && <span className="text-xs text-gray-500">Waiting for {waiting}</span>}
      <Modal open={asking} title={`Approve: ${approval.stepLabel}`} okText="Approve" onCancel={() => setAsking(false)} afterClose={() => setNote("")}
        okButtonProps={{ disabled: !note.trim() }} onOk={() => { onApprove(note.trim()); setAsking(false); }}>
        <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Note (required for this step)" value={note} onChange={(e) => setNote(e.target.value)} />
      </Modal>
    </span>
  );
}

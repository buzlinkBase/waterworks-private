import { useState } from "react";
import { Input, Modal, Tooltip } from "antd";
import { CheckOutlined, ClockCircleOutlined, CloseOutlined, RollbackOutlined } from "@ant-design/icons";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import type { ApprovalInfo } from "../models/approval.model";

interface Props {
  approval: ApprovalInfo | null | undefined;
  loading?: boolean;
  /** The note is asked here when the step needs one, unless the caller has its own approval form. */
  onApprove: (note: string | null) => void;
  ownForm?: boolean;
  onReject: () => void;
}

/**
 * What declining is called for this person: Reject for someone who decides the request, Withdraw for the requester
 * taking their own request back (they may decline it but not approve it).
 */
export const declineWord = (approval: ApprovalInfo | null | undefined): "Reject" | "Withdraw" =>
  approval && !approval.canDecide && approval.canDecline ? "Withdraw" : "Reject";

/** Approve and Reject, shown only to whom the location's workflow lets decide; others see who it waits for. */
export function DecisionButtons({ approval, loading, onApprove, ownForm, onReject }: Props) {
  const [asking, setAsking] = useState(false);
  const [note, setNote] = useState("");
  if (!approval) return null;
  const waiting = approval.waitingFor.join(", ");
  return (
    <RowActions>
      {approval.canDecide && (
        <IconAction
          title={approval.isOverride ? "Approve as Owner/Admin (you are not an approver of this step)" : "Approve"}
          icon={<CheckOutlined />} write loading={loading}
          onClick={() => (approval.noteRequired && !ownForm ? setAsking(true) : onApprove(null))}
        />
      )}
      {approval.canDecline && <IconAction title={declineWord(approval)} icon={declineWord(approval) === "Withdraw" ? <RollbackOutlined /> : <CloseOutlined />} danger write onClick={onReject} />}
      {!approval.canDecide && waiting && (
        <Tooltip title={`Waiting for ${waiting}`}><ClockCircleOutlined aria-label={`Waiting for ${waiting}`} className="px-2 opacity-65" /></Tooltip>
      )}
      <Modal open={asking} title={`Approve: ${approval.stepLabel}`} okText="Approve" onCancel={() => setAsking(false)} afterClose={() => setNote("")}
        okButtonProps={{ disabled: !note.trim() }} onOk={() => { onApprove(note.trim()); setAsking(false); }}>
        <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Note (required for this step)" value={note} onChange={(e) => setNote(e.target.value)} />
      </Modal>
    </RowActions>
  );
}

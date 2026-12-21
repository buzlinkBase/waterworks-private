import { useState } from "react";
import { Checkbox, DatePicker, Form, Input, Modal, Space } from "antd";
import dayjs from "dayjs";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { DecisionButtons } from "@/app/modules/approvals/components/decision-buttons";
import { useApprove, useReject, useRenew, useRevoke, useSetDocuments } from "../hooks/use-discount-queries";
import type { Enrollment } from "../models/discount.model";

type Mode = "documents" | "approve" | "reject" | "revoke" | "renew" | null;

/** The buttons of one enrollment row, by what can be done to it now. */
export function EnrollmentActions({ enrollment: e }: { enrollment: Enrollment }) {
  const [mode, setMode] = useState<Mode>(null);
  const close = () => setMode(null);
  const closed = e.status === "Rejected" || e.status === "Revoked";
  return (
    <>
      <Space size="small">
        {!closed && e.requiredDocuments.length > 0 && (
          <PermissionGate permission="waterworks:Discount:Request"><Button size="small" onClick={() => setMode("documents")}>Documents</Button></PermissionGate>
        )}
        <PermissionGate permission="waterworks:Discount:Approve">
          {e.status === "Pending" && <DecisionButtons approval={e.approval} ownForm onApprove={() => setMode("approve")} onReject={() => setMode("reject")} />}
          {(e.status === "Approved" || e.status === "Expired") && <Button size="small" onClick={() => setMode("renew")}>Renew</Button>}
          {(e.status === "Approved" || e.status === "Expired") && <Button size="small" danger onClick={() => setMode("revoke")}>Revoke</Button>}
        </PermissionGate>
      </Space>
      <DocumentsModal enrollment={e} open={mode === "documents"} onClose={close} />
      <ApproveModal enrollment={e} open={mode === "approve"} onClose={close} />
      <RenewModal enrollment={e} open={mode === "renew"} onClose={close} />
      <ReasonModal enrollment={e} kind="reject" open={mode === "reject"} onClose={close} />
      <ReasonModal enrollment={e} kind="revoke" open={mode === "revoke"} onClose={close} />
    </>
  );
}

interface ModalProps { enrollment: Enrollment; open: boolean; onClose: () => void }

function DocumentsModal({ enrollment: e, open, onClose }: ModalProps) {
  const save = useSetDocuments();
  const [docs, setDocs] = useState<string[]>(e.documentsReceived);
  return (
    <Modal open={open} title={`Documents of ${e.consumerName}`} okText="Save" onCancel={onClose} afterOpenChange={(o) => o && setDocs(e.documentsReceived)}
      okButtonProps={{ loading: save.isPending }} onOk={async () => { await save.mutateAsync({ id: e.id, documents: docs }); onClose(); }}>
      <p className="mt-0 text-gray-500">Tick what has been shown for {e.typeName}.</p>
      <Checkbox.Group className="flex flex-col gap-1" value={docs} onChange={(v) => setDocs(v as string[])} options={e.requiredDocuments} />
    </Modal>
  );
}

function ApproveModal({ enrollment: e, open, onClose }: ModalProps) {
  const approve = useApprove();
  const [from, setFrom] = useState<dayjs.Dayjs | null>(null);
  const [to, setTo] = useState<dayjs.Dayjs | null>(null);
  const [note, setNote] = useState("");
  const noteMissing = !!e.approval?.noteRequired && !note.trim();
  return (
    <Modal open={open} title={`Approve ${e.typeName} for ${e.consumerName}`} okText="Approve" onCancel={onClose} afterClose={() => { setFrom(null); setTo(null); setNote(""); }}
      okButtonProps={{ disabled: e.missingDocuments.length > 0 || noteMissing, loading: approve.isPending }}
      onOk={async () => { await approve.mutateAsync({ id: e.id, validFrom: from?.format("YYYY-MM-DD") ?? null, validTo: to?.format("YYYY-MM-DD") ?? null, note: note.trim() || null }); onClose(); }}>
      {e.missingDocuments.length > 0 && <p className="text-red-600">Not on file yet: {e.missingDocuments.join(", ")}.</p>}
      <Form layout="vertical">
        <Form.Item label="Starts" extra="Today if left empty."><DatePicker className="w-full" value={from} onChange={setFrom} /></Form.Item>
        <Form.Item label="Renewal date" extra="Counted from the start by the discount's validity if left empty."><DatePicker className="w-full" value={to} onChange={setTo} /></Form.Item>
        <Form.Item label="Note" extra={e.approval?.noteRequired ? "Required for this step." : undefined}><Input.TextArea rows={2} maxLength={500} value={note} onChange={(ev) => setNote(ev.target.value)} /></Form.Item>
      </Form>
    </Modal>
  );
}

function RenewModal({ enrollment: e, open, onClose }: ModalProps) {
  const renew = useRenew();
  const [to, setTo] = useState<dayjs.Dayjs | null>(null);
  return (
    <Modal open={open} title={`Renew ${e.typeName} for ${e.consumerName}`} okText="Renew" onCancel={onClose} afterClose={() => setTo(null)}
      okButtonProps={{ disabled: e.missingDocuments.length > 0, loading: renew.isPending }}
      onOk={async () => { await renew.mutateAsync({ id: e.id, validTo: to?.format("YYYY-MM-DD") ?? null }); onClose(); }}>
      {e.missingDocuments.length > 0 && <p className="text-red-600">Documents to show again: {e.missingDocuments.join(", ")}.</p>}
      <Form layout="vertical">
        <Form.Item label="New renewal date" extra="One validity period after the current date (or from today if it has lapsed) if left empty.">
          <DatePicker className="w-full" value={to} onChange={setTo} />
        </Form.Item>
      </Form>
    </Modal>
  );
}

function ReasonModal({ enrollment: e, kind, open, onClose }: ModalProps & { kind: "reject" | "revoke" }) {
  const reject = useReject();
  const revoke = useRevoke();
  const [reason, setReason] = useState("");
  const action = kind === "reject" ? reject : revoke;
  return (
    <Modal open={open} title={`${kind === "reject" ? "Reject" : "Revoke"} ${e.typeName} for ${e.consumerName}`} okText={kind === "reject" ? "Reject" : "Revoke"} onCancel={onClose} afterClose={() => setReason("")}
      okButtonProps={{ danger: true, disabled: !reason.trim(), loading: action.isPending }}
      onOk={async () => { await action.mutateAsync({ id: e.id, reason: reason.trim() }); onClose(); }}>
      <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Why? (required)" value={reason} onChange={(ev) => setReason(ev.target.value)} />
    </Modal>
  );
}

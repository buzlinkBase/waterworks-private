import { useState } from "react";
import { Checkbox, DatePicker, Form, Input, Modal } from "antd";
import { FileOutlined, IdcardOutlined, ReloadOutlined, StopOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { DecisionButtons, declineWord } from "@/app/modules/approvals/components/decision-buttons";
import { useApprove, useDiscountTypes, useReject, useRenew, useRevoke, useSetDetails, useSetDocuments } from "../hooks/use-discount-queries";
import type { Enrollment } from "../models/discount.model";
import { VatChoice } from "./vat-choice";

type Mode = "documents" | "details" | "approve" | "reject" | "revoke" | "renew" | null;

/** The buttons of one enrollment row, by what can be done to it now. */
export function EnrollmentActions({ enrollment: e }: { enrollment: Enrollment }) {
  const [mode, setMode] = useState<Mode>(null);
  const close = () => setMode(null);
  const closed = e.status === "Rejected" || e.status === "Revoked";
  return (
    <>
      <RowActions>
        {e.status === "Pending" && (
          <PermissionGate permission="waterworks:Discount:Request"><IconAction title="ID and E-VAT details" icon={<IdcardOutlined />} write onClick={() => setMode("details")} /></PermissionGate>
        )}
        {!closed && e.requiredDocuments.length > 0 && (
          <PermissionGate permission="waterworks:Discount:Request"><IconAction title="Documents" icon={<FileOutlined />} write onClick={() => setMode("documents")} /></PermissionGate>
        )}
        <PermissionGate permission="waterworks:Discount:Approve">
          {e.status === "Pending" && <DecisionButtons approval={e.approval} ownForm onApprove={() => setMode("approve")} onReject={() => setMode("reject")} />}
          {(e.status === "Approved" || e.status === "Expired") && <IconAction title="Renew" icon={<ReloadOutlined />} write onClick={() => setMode("renew")} />}
          {(e.status === "Approved" || e.status === "Expired") && <IconAction title="Revoke" icon={<StopOutlined />} danger write onClick={() => setMode("revoke")} />}
        </PermissionGate>
      </RowActions>
      <DocumentsModal enrollment={e} open={mode === "documents"} onClose={close} />
      <DetailsModal enrollment={e} open={mode === "details"} onClose={close} />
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

function DetailsModal({ enrollment: e, open, onClose }: ModalProps) {
  const save = useSetDetails();
  const [idNumber, setIdNumber] = useState(e.idNumber ?? "");
  const [beneficiary, setBeneficiary] = useState(e.beneficiaryName ?? "");
  const [vatExempt, setVatExempt] = useState(e.vatExempt);
  const { data: types } = useDiscountTypes();
  return (
    <Modal open={open} title={`ID and E-VAT details of ${e.consumerName}`} okText="Save" onCancel={onClose} afterOpenChange={(o) => { if (o) { setIdNumber(e.idNumber ?? ""); setBeneficiary(e.beneficiaryName ?? ""); setVatExempt(e.vatExempt); } }}
      okButtonProps={{ loading: save.isPending }} onOk={async () => { await save.mutateAsync({ id: e.id, idNumber: idNumber.trim() || null, beneficiaryName: beneficiary.trim() || null, vatExempt }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="ID number" extra={`The number on the ID shown for ${e.typeName}. One ID can back one active enrollment.`}><Input maxLength={50} value={idNumber} onChange={(ev) => setIdNumber(ev.target.value)} /></Form.Item>
        <Form.Item label="Discount is for" extra="Empty: the account holder."><Input maxLength={200} value={beneficiary} onChange={(ev) => setBeneficiary(ev.target.value)} /></Form.Item>
        <VatChoice byDiscount={types?.find((t) => t.id === e.discountTypeId)?.exemptsVat} value={vatExempt} onChange={setVatExempt} />
      </Form>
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
      <p>{e.noVat ? "E-VAT is not charged on bills given this discount." : "E-VAT is charged, unless the consumer is marked VAT exempt."}</p>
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
    <Modal open={open} title={`${kind === "reject" ? declineWord(e.approval) : "Revoke"} ${e.typeName} for ${e.consumerName}`} okText={kind === "reject" ? declineWord(e.approval) : "Revoke"} onCancel={onClose} afterClose={() => setReason("")}
      okButtonProps={{ danger: true, disabled: !reason.trim(), loading: action.isPending }}
      onOk={async () => { await action.mutateAsync({ id: e.id, reason: reason.trim() }); onClose(); }}>
      <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Why? (required)" value={reason} onChange={(ev) => setReason(ev.target.value)} />
    </Modal>
  );
}

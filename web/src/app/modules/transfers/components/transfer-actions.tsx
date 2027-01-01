import { useState } from "react";
import { DatePicker, Form, Input, InputNumber, Modal, Radio } from "antd";
import { CloseCircleOutlined, CloseOutlined, FileDoneOutlined, FileSearchOutlined, SwapOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { DecisionButtons, declineWord } from "@/app/modules/approvals/components/decision-buttons";
import { RowActions } from "@/shared/components/row-actions";
import { useApproveTransfer, useCancelTransfer, useInspectTransfer, useRejectTransfer, useSaveTransferDocuments, useTransferRules } from "../hooks/use-transfer-queries";
import type { Transfer } from "../models/transfer.model";
import { finishedLines, type ChargeDraft } from "../utils/charge-draft";
import { ChargeLines } from "./charge-lines";
import { DocumentChecks } from "./document-checks";
import { MoveModal } from "./move-modal";

type Mode = "documents" | "inspect" | "reject" | "move" | null;

/** The buttons of one transfer, by the step it is at. */
export function TransferActions({ transfer: t }: { transfer: Transfer }) {
  const [mode, setMode] = useState<Mode>(null);
  const approve = useApproveTransfer();
  const cancel = useCancelTransfer();
  const { data: rules } = useTransferRules();
  const close = () => setMode(null);
  const open = t.status === "ForInspection" || t.status === "ForApproval" || t.status === "Approved";
  const hasDocuments = (rules?.documents.length ?? 0) > 0 || t.documents.length > 0;
  const askCancel = () => Modal.confirm({
    title: `Cancel ${t.transferNumber}?`, okText: "Cancel the transfer", cancelText: "Keep it", okButtonProps: { danger: true },
    content: t.status === "Approved" && t.chargesTotal > 0 ? "The connection stays where it is and the transfer's charges are taken back." : "The connection stays where it is.",
    onOk: () => cancel.mutateAsync(t.id),
  });
  return (
    <>
      <RowActions>
        {t.status === "ForInspection" && <PermissionGate permission="waterworks:Service Application:Inspect"><IconAction title="Inspect" icon={<FileSearchOutlined />} write onClick={() => setMode("inspect")} /></PermissionGate>}
        {t.status === "ForInspection" && <PermissionGate permission="waterworks:Service Application:Approve"><IconAction title="Reject" icon={<CloseOutlined />} danger write onClick={() => setMode("reject")} /></PermissionGate>}
        {t.status === "ForApproval" && <PermissionGate permission="waterworks:Service Application:Approve"><DecisionButtons approval={t.approval} loading={approve.isPending} onApprove={(note) => approve.mutate({ id: t.id, note })} onReject={() => setMode("reject")} /></PermissionGate>}
        {t.status === "Approved" && (
          <PermissionGate permission="waterworks:Service Application:Install">
            <IconAction title={t.blockers.length > 0 ? t.blockers.join(" ") : "Record the move"} icon={<SwapOutlined />} write disabled={t.blockers.length > 0} onClick={() => setMode("move")} />
          </PermissionGate>
        )}
        {open && hasDocuments && <PermissionGate permission="waterworks:Service Application:Create"><IconAction title="Documents" icon={<FileDoneOutlined />} write onClick={() => setMode("documents")} /></PermissionGate>}
        {open && <PermissionGate permission="waterworks:Service Application:Create"><IconAction title="Cancel the transfer" icon={<CloseCircleOutlined />} write onClick={askCancel} /></PermissionGate>}
      </RowActions>
      <DocumentsModal transfer={t} asked={rules?.documents ?? []} open={mode === "documents"} onClose={close} />
      <InspectModal transfer={t} open={mode === "inspect"} onClose={close} />
      <RejectModal transfer={t} open={mode === "reject"} onClose={close} />
      <MoveModal transfer={t} open={mode === "move"} onClose={close} />
    </>
  );
}

interface ModalProps { transfer: Transfer; open: boolean; onClose: () => void }

function DocumentsModal({ transfer: t, asked, open, onClose }: ModalProps & { asked: string[] }) {
  const save = useSaveTransferDocuments();
  const [draft, setDraft] = useState<string[] | null>(null);
  const documents = draft ?? t.documents;
  return (
    <Modal open={open} title={`Documents of ${t.transferNumber} · ${t.consumerName}`} okText="Save" onCancel={onClose} afterClose={() => setDraft(null)}
      okButtonProps={{ disabled: !draft, loading: save.isPending }}
      onOk={async () => { await save.mutateAsync({ id: t.id, documents }); onClose(); }}>
      <p className="mt-0 text-gray-500">Tick what the consumer has given.</p>
      <DocumentChecks asked={asked} value={documents} onChange={setDraft} />
    </Modal>
  );
}

/** Lines the request already has, kept as they were typed. The standard fee isn't among them. */
const addedLines = (t: Transfer): ChargeDraft[] => t.charges.filter((c) => !c.isStandard).map(({ description, amount }) => ({ description, amount }));

function InspectModal({ transfer: t, open, onClose }: ModalProps) {
  const inspect = useInspectTransfer();
  const [passed, setPassed] = useState(true);
  const [notes, setNotes] = useState("");
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const [lat, setLat] = useState<number | null>(null);
  const [lng, setLng] = useState<number | null>(null);
  const [draft, setDraft] = useState<ChargeDraft[] | null>(null);
  const charges = draft ?? addedLines(t);
  const lines = finishedLines(charges);
  return (
    <Modal open={open} title={`Inspect ${t.transferNumber} · ${t.consumerName}`} okText="Save inspection" onCancel={onClose} destroyOnHidden width={600}
      afterClose={() => { setPassed(true); setNotes(""); setOn(null); setLat(null); setLng(null); setDraft(null); }}
      okButtonProps={{ disabled: !notes.trim() || lines === null || (lat === null) !== (lng === null), loading: inspect.isPending }}
      onOk={async () => { await inspect.mutateAsync({ id: t.id, body: { passed, notes: notes.trim(), inspectedOn: on?.format("YYYY-MM-DD") ?? null, latitude: lat, longitude: lng, charges: lines ?? [] } }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Result"><Radio.Group optionType="button" value={passed} onChange={(e) => setPassed(e.target.value as boolean)} options={[{ value: true, label: "Passed" }, { value: false, label: "Failed" }]} /></Form.Item>
        <Form.Item label="What was found" required extra="A failed inspection ends the request."><Input.TextArea autoFocus rows={3} maxLength={1000} value={notes} onChange={(e) => setNotes(e.target.value)} /></Form.Item>
        <div className="grid gap-x-3 sm:grid-cols-3">
          <Form.Item label="Inspected on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
          <Form.Item label="Latitude"><InputNumber className="w-full!" min={-90} max={90} precision={6} value={lat} onChange={setLat} /></Form.Item>
          <Form.Item label="Longitude"><InputNumber className="w-full!" min={-180} max={180} precision={6} value={lng} onChange={setLng} /></Form.Item>
        </div>
        {passed && <Form.Item label="Charges" extra="Materials, a road-cutting permit. The standard fee is added by itself."><ChargeLines value={charges} onChange={setDraft} /></Form.Item>}
      </Form>
    </Modal>
  );
}

function RejectModal({ transfer: t, open, onClose }: ModalProps) {
  const reject = useRejectTransfer();
  const [reason, setReason] = useState("");
  return (
    <Modal open={open} title={`${declineWord(t.approval)} ${t.transferNumber} · ${t.consumerName}`} okText={declineWord(t.approval)} onCancel={onClose} afterClose={() => setReason("")}
      okButtonProps={{ danger: true, disabled: !reason.trim(), loading: reject.isPending }}
      onOk={async () => { await reject.mutateAsync({ id: t.id, reason: reason.trim() }); onClose(); }}>
      <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Why? (required)" value={reason} onChange={(e) => setReason(e.target.value)} />
    </Modal>
  );
}

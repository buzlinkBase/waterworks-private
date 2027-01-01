import { useState } from "react";
import { Alert, Checkbox, DatePicker, Form, Input, InputNumber, Modal, Radio, Typography } from "antd";
import { ApiOutlined, CloseCircleOutlined, CloseOutlined, DisconnectOutlined, EyeOutlined, PrinterOutlined, UndoOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { DecisionButtons, declineWord } from "@/app/modules/approvals/components/decision-buttons";
import { errorText } from "@/app/modules/charges/components/step-modal";
import { useCurrency } from "@/shared/hooks/use-currency";
import { useSettled } from "@/shared/hooks/use-settled";
import { formatMoney, formatReading } from "@/shared/utils/format";
import { useApproveOrder, useCancelOrder, useDisconnect, useFinalCharge, useReconnect, useRecordVisit, useRejectOrder, useRequestReconnection, useUndoReconnection } from "../hooks/use-disconnection-queries";
import type { Order, VisitResult } from "../models/disconnection.model";
import { openFile } from "@/shared/utils/open-file";
import { disconnectionApi } from "../services/disconnection.api";
import { VISIT_LABEL } from "../utils/order-steps";

type Mode = "reject" | "visit" | "disconnect" | "reconnect" | null;

/** The buttons of one work order, by the step it is at. */
export function OrderActions({ order: o }: { order: Order }) {
  const [mode, setMode] = useState<Mode>(null);
  const approve = useApproveOrder();
  const cancel = useCancelOrder();
  const ask = useRequestReconnection();
  const undo = useUndoReconnection();
  // Once what was overdue is paid, anyone who makes orders may cancel.
  const paid = o.overdueNow === 0;
  const askUndo = () => Modal.confirm({
    title: "Undo the reconnection request?", okText: "Undo the request", cancelText: "Keep it",
    content: o.reconnectionFee > 0 ? "The consumer stays disconnected and the reconnection fee is cancelled." : "The consumer stays disconnected.",
    onOk: () => undo.mutateAsync(o.id),
  });
  const close = () => setMode(null);
  return (
    <>
      <RowActions>
        {o.reasonKind === "ConsumerRequest" && <IconAction title="Print the application" icon={<PrinterOutlined />} onClick={() => void openFile(disconnectionApi.applicationPdf(o.id))} />}
        {o.status === "Pending" && <PermissionGate permission="waterworks:Disconnection:Approve"><DecisionButtons approval={o.approval} loading={approve.isPending} onApprove={(note) => approve.mutate({ id: o.id, note })} onReject={() => setMode("reject")} /></PermissionGate>}
        {o.status === "Approved" && <PermissionGate permission="waterworks:Disconnection:Approve"><IconAction title="Reject" icon={<CloseOutlined />} danger write onClick={() => setMode("reject")} /></PermissionGate>}
        {(o.status === "Pending" || o.status === "Approved") && (o.isMine || paid) && <PermissionGate permission="waterworks:Disconnection:Request"><IconAction title="Cancel the order" icon={<CloseCircleOutlined />} write onClick={() => cancel.mutate(o.id)} /></PermissionGate>}
        {o.status === "Approved" && <PermissionGate permission="waterworks:Disconnection:Execute"><IconAction title="Visited, not disconnected" icon={<EyeOutlined />} write onClick={() => setMode("visit")} /></PermissionGate>}
        {o.status === "Approved" && <PermissionGate permission="waterworks:Disconnection:Execute"><IconAction disabled={paid} title={paid ? "Paid: cancel the order instead" : "Mark disconnected"} icon={<DisconnectOutlined />} write onClick={() => setMode("disconnect")} /></PermissionGate>}
        {o.status === "Disconnected" && o.consumerState === "Disconnected" && <PermissionGate permission="waterworks:Disconnection:Request"><IconAction title="Request reconnection" icon={<ApiOutlined />} write loading={ask.isPending} onClick={() => ask.mutate(o.id)} /></PermissionGate>}
        {o.status === "Reconnecting" && <PermissionGate permission="waterworks:Disconnection:Request"><IconAction title="Undo the request" icon={<UndoOutlined />} write loading={undo.isPending} onClick={askUndo} /></PermissionGate>}
        {o.status === "Reconnecting" && <PermissionGate permission="waterworks:Disconnection:Execute"><IconAction title={o.balance > 0 ? "Everything owed must be paid first" : "Mark reconnected"} icon={<ApiOutlined />} write disabled={o.balance > 0} onClick={() => setMode("reconnect")} /></PermissionGate>}
      </RowActions>
      <RejectModal order={o} open={mode === "reject"} onClose={close} />
      <VisitModal order={o} open={mode === "visit"} onClose={close} />
      <DisconnectModal order={o} open={mode === "disconnect"} onClose={close} />
      <ReconnectModal order={o} open={mode === "reconnect"} onClose={close} />
    </>
  );
}

interface ModalProps { order: Order; open: boolean; onClose: () => void }

function RejectModal({ order: o, open, onClose }: ModalProps) {
  const reject = useRejectOrder();
  const [reason, setReason] = useState("");
  return (
    <Modal open={open} title={`${declineWord(o.approval)} ${o.orderNumber} · ${o.consumerName}`} okText={declineWord(o.approval)} onCancel={onClose} afterClose={() => setReason("")}
      okButtonProps={{ danger: true, disabled: !reason.trim(), loading: reject.isPending }}
      onOk={async () => { await reject.mutateAsync({ id: o.id, reason: reason.trim() }); onClose(); }}>
      <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Why? (required)" value={reason} onChange={(e) => setReason(e.target.value)} />
    </Modal>
  );
}

function VisitModal({ order: o, open, onClose }: ModalProps) {
  const visit = useRecordVisit();
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const [result, setResult] = useState<VisitResult>("NobodyHome");
  const [note, setNote] = useState("");
  return (
    <Modal open={open} title={`Visited ${o.consumerName}, not disconnected`} okText="Save the visit" onCancel={onClose} afterClose={() => { setOn(null); setResult("NobodyHome"); setNote(""); }}
      okButtonProps={{ loading: visit.isPending, disabled: result === "Other" && !note.trim() }}
      onOk={async () => { await visit.mutateAsync({ id: o.id, on: on?.format("YYYY-MM-DD") ?? null, result, note: note.trim() || null }); onClose(); }}>
      <p className="mt-0 text-gray-500">The order stays open, so the crew can come back.</p>
      <Form layout="vertical">
        <Form.Item label="What happened"><Radio.Group className="flex flex-col gap-2" value={result} onChange={(e) => setResult(e.target.value as VisitResult)} options={(Object.keys(VISIT_LABEL) as VisitResult[]).map((r) => ({ value: r, label: VISIT_LABEL[r] }))} /></Form.Item>
        <Form.Item label="Visited on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
        <Form.Item label="Note" required={result === "Other"}><Input.TextArea rows={2} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} /></Form.Item>
      </Form>
    </Modal>
  );
}

function DisconnectModal({ order: o, open, onClose }: ModalProps) {
  const disconnect = useDisconnect();
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const [reading, setReading] = useState<number | null>(null);
  const [unreadable, setUnreadable] = useState(false);
  const [why, setWhy] = useState("");
  const currency = useCurrency();
  const day = on?.format("YYYY-MM-DD") ?? null;
  const asked = useSettled(unreadable ? null : reading);
  const charge = useFinalCharge(o.id, day, asked, open);
  // The meter's own facts stay on screen while a new reading is being priced or was refused.
  const meter = useFinalCharge(o.id, day, null, open).data;
  const problem = errorText(charge.error);
  const needsReading = meter?.needsReading ?? true;
  const settling = !unreadable && (asked !== reading || charge.isFetching);
  const ready = !!meter && !problem && !settling && (!needsReading || (unreadable ? !!why.trim() : reading !== null));
  return (
    <Modal open={open} title={`Disconnect ${o.consumerName}`} okText="Mark disconnected" onCancel={onClose} afterClose={() => { setOn(null); setReading(null); setUnreadable(false); setWhy(""); }}
      okButtonProps={{ loading: disconnect.isPending, disabled: !ready }}
      onOk={async () => { await disconnect.mutateAsync({ id: o.id, on: day, finalReading: needsReading && !unreadable ? reading : null, unreadableReason: unreadable ? why.trim() : null }); onClose(); }}>
      <p className="mt-0 text-gray-500">Record the visit once the service is cut. The consumer stops being billed until reconnected.</p>
      <Form layout="vertical">
        <Form.Item label="Disconnected on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
        {needsReading && (
          <>
            <Form.Item label={`Meter reading when cut${meter?.meterNo ? ` (meter ${meter.meterNo})` : ""}`} required={!unreadable}
              extra={meter && `Last reading ${formatReading(meter.lastReading)}. Billed up to ${formatReading(meter.billedUpTo)}.`}>
              <InputNumber className="w-full" min={0} precision={3} disabled={unreadable} value={reading} onChange={setReading} />
            </Form.Item>
            <Form.Item><Checkbox checked={unreadable} onChange={(e) => setUnreadable(e.target.checked)}>The meter could not be read</Checkbox></Form.Item>
            {unreadable && <Form.Item label="Why" required extra="Nothing is charged now. The usage goes on the first bill after reconnection."><Input maxLength={200} value={why} onChange={(e) => setWhy(e.target.value)} /></Form.Item>}
          </>
        )}
      </Form>
      {problem && <Alert type="error" showIcon message={problem} />}
      {!problem && !unreadable && reading !== null && charge.data && !settling && (
        <Alert type="info" message={charge.data.amount > 0 ? `Last usage: ${formatReading(charge.data.usage)} m³, ${formatMoney(charge.data.amount, currency)}` : "No water used since the last bill. Nothing is charged."}
          description={charge.data.amount > 0 && (
            <>
              {charge.data.lines.map((l, i) => <div key={i} className="flex justify-between gap-4"><span>{l.description}</span><span>{formatMoney(l.amount, currency)}</span></div>)}
              <Typography.Text type="secondary">The consumer will owe {formatMoney(charge.data.balanceAfter, currency)} in all.</Typography.Text>
            </>
          )} />
      )}
    </Modal>
  );
}

function ReconnectModal({ order: o, open, onClose }: ModalProps) {
  const reconnect = useReconnect();
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  return (
    <Modal open={open} title={`Reconnect ${o.consumerName}`} okText="Mark reconnected" onCancel={onClose} afterClose={() => setOn(null)}
      okButtonProps={{ loading: reconnect.isPending }}
      onOk={async () => { await reconnect.mutateAsync({ id: o.id, on: on?.format("YYYY-MM-DD") ?? null }); onClose(); }}>
      <p className="mt-0 text-gray-500">The account becomes Active again and is billed from the next period.</p>
      <Form layout="vertical"><Form.Item label="Reconnected on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item></Form>
    </Modal>
  );
}

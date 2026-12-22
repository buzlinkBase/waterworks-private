import { useState } from "react";
import { DatePicker, Form, Input, InputNumber, Modal } from "antd";
import { ApiOutlined, CloseCircleOutlined, CloseOutlined, DisconnectOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { DecisionButtons, declineWord } from "@/app/modules/approvals/components/decision-buttons";
import { useApproveOrder, useCancelOrder, useDisconnect, useReconnect, useRejectOrder, useRequestReconnection } from "../hooks/use-disconnection-queries";
import type { Order } from "../models/disconnection.model";

type Mode = "reject" | "disconnect" | "reconnect" | null;

/** The buttons of one work order, by the step it is at. */
export function OrderActions({ order: o }: { order: Order }) {
  const [mode, setMode] = useState<Mode>(null);
  const approve = useApproveOrder();
  const cancel = useCancelOrder();
  const ask = useRequestReconnection();
  const close = () => setMode(null);
  return (
    <>
      <RowActions>
        {o.status === "Pending" && <PermissionGate permission="waterworks:Disconnection:Approve"><DecisionButtons approval={o.approval} loading={approve.isPending} onApprove={(note) => approve.mutate({ id: o.id, note })} onReject={() => setMode("reject")} /></PermissionGate>}
        {o.status === "Approved" && <PermissionGate permission="waterworks:Disconnection:Approve"><IconAction title="Reject" icon={<CloseOutlined />} danger write onClick={() => setMode("reject")} /></PermissionGate>}
        {(o.status === "Pending" || o.status === "Approved") && o.isMine && <PermissionGate permission="waterworks:Disconnection:Request"><IconAction title="Cancel the order" icon={<CloseCircleOutlined />} write onClick={() => cancel.mutate(o.id)} /></PermissionGate>}
        {o.status === "Approved" && <PermissionGate permission="waterworks:Disconnection:Execute"><IconAction title="Mark disconnected" icon={<DisconnectOutlined />} write onClick={() => setMode("disconnect")} /></PermissionGate>}
        {o.status === "Disconnected" && <PermissionGate permission="waterworks:Disconnection:Request"><IconAction title="Request reconnection" icon={<ApiOutlined />} write loading={ask.isPending} onClick={() => ask.mutate(o.id)} /></PermissionGate>}
        {o.status === "Reconnecting" && <PermissionGate permission="waterworks:Disconnection:Execute"><IconAction title={o.balance > 0 ? "Everything owed must be paid first" : "Mark reconnected"} icon={<ApiOutlined />} write disabled={o.balance > 0} onClick={() => setMode("reconnect")} /></PermissionGate>}
      </RowActions>
      <RejectModal order={o} open={mode === "reject"} onClose={close} />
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

function DisconnectModal({ order: o, open, onClose }: ModalProps) {
  const disconnect = useDisconnect();
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const [reading, setReading] = useState<number | null>(null);
  return (
    <Modal open={open} title={`Disconnect ${o.consumerName}`} okText="Mark disconnected" onCancel={onClose} afterClose={() => { setOn(null); setReading(null); }}
      okButtonProps={{ loading: disconnect.isPending }}
      onOk={async () => { await disconnect.mutateAsync({ id: o.id, on: on?.format("YYYY-MM-DD") ?? null, finalReading: reading }); onClose(); }}>
      <p className="mt-0 text-gray-500">Record the visit once the service is cut. The consumer stops being billed until reconnected.</p>
      <Form layout="vertical">
        <Form.Item label="Disconnected on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
        <Form.Item label="Meter reading when cut"><InputNumber className="w-full" min={0} precision={3} value={reading} onChange={setReading} /></Form.Item>
      </Form>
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

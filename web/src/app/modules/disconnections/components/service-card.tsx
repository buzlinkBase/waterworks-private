import { useState } from "react";
import { Alert, Card, Input, Modal, Radio, Spin, Typography } from "antd";
import { ApiOutlined, DisconnectOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useCreateForConsumer, useOrders, useRequestReconnectionFor } from "../hooks/use-disconnection-queries";
import type { DisconnectionReason } from "../models/disconnection.model";
import { REASON_LABEL } from "../utils/order-steps";
import { OrderActions } from "./order-actions";
import { OrderSteps } from "./order-drawer";

const IN_PROGRESS = ["Pending", "Approved", "Disconnected", "Reconnecting"];

/** The consumer's water service: on or cut, the step their work order is at, and what can be done next. */
export function ServiceCard({ consumerId, consumerName, state }: { consumerId: string; consumerName: string; state: string }) {
  const { data, isLoading } = useOrders({ consumerId, page: 1, pageSize: 1 });
  const ask = useRequestReconnectionFor();
  const [asking, setAsking] = useState(false);
  const latest = data?.items[0];
  const order = latest && IN_PROGRESS.includes(latest.status) ? latest : null;
  if (state !== "Active" && state !== "Disconnected") return null;

  return (
    <Card title="Service" extra={order ? <OrderActions order={order} /> : (
      <PermissionGate permission="waterworks:Disconnection:Request">
        {state === "Active"
          ? <Button icon={<DisconnectOutlined />} disabled={isLoading} onClick={() => setAsking(true)}>Disconnect</Button>
          : <Button type="primary" icon={<ApiOutlined />} disabled={isLoading} loading={ask.isPending} onClick={() => ask.mutate(consumerId)}>Request reconnection</Button>}
      </PermissionGate>
    )}>
      {isLoading ? <Spin /> : order ? (
        <>
          <Typography.Paragraph strong>{order.orderNumber}</Typography.Paragraph>
          <OrderSteps order={order} />
        </>
      ) : (
        <Typography.Text type="secondary">{state === "Active" ? "Water service is on." : "Disconnected, with no work order here. Request reconnection when the consumer asks for it."}</Typography.Text>
      )}
      <DisconnectRequestModal open={asking} consumerId={consumerId} consumerName={consumerName} onClose={() => setAsking(false)} />
    </Card>
  );
}

function DisconnectRequestModal({ open, consumerId, consumerName, onClose }: { open: boolean; consumerId: string; consumerName: string; onClose: () => void }) {
  const create = useCreateForConsumer();
  const [reason, setReason] = useState<DisconnectionReason>("UnpaidBills");
  const [notes, setNotes] = useState("");
  const violation = reason === "Violation";
  return (
    <Modal open={open} title={`Disconnect ${consumerName}`} okText="Make the work order" onCancel={onClose} afterClose={() => { setReason("UnpaidBills"); setNotes(""); }}
      okButtonProps={{ loading: create.isPending, disabled: violation && !notes.trim() }}
      onOk={async () => { await create.mutateAsync({ consumerId, reason, notes: notes.trim() || null }); onClose(); }}>
      <Alert className="mb-4" type="info" showIcon message="This makes a work order. It must be approved before the crew cuts the service." />
      <Radio.Group className="mb-4 flex flex-col gap-2" value={reason} onChange={(e) => setReason(e.target.value as DisconnectionReason)}
        options={(["UnpaidBills", "ConsumerRequest", "Violation"] as const).map((r) => ({ value: r, label: REASON_LABEL[r] }))} />
      <Input.TextArea rows={3} maxLength={500} placeholder={violation ? "What is the violation? (required)" : "Note for the crew (optional)"} value={notes} onChange={(e) => setNotes(e.target.value)} />
    </Modal>
  );
}

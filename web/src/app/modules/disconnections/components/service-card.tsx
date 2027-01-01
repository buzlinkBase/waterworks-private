import { useState } from "react";
import { Card, Spin, Typography } from "antd";
import { ApiOutlined, CalendarOutlined, DisconnectOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useOrders, usePromises, useRequestReconnectionFor } from "../hooks/use-disconnection-queries";
import { ConsumerPromises } from "./consumer-promises";
import { PromiseModal } from "./promise-modal";
import { DisconnectionApplicationModal } from "./disconnection-application-modal";
import { OrderActions } from "./order-actions";
import { OrderSteps } from "./order-drawer";

const IN_PROGRESS = ["Pending", "Approved", "Disconnected", "Reconnecting"];

/** The consumer's water service: on or cut, the step their work order is at, and what can be done next. */
export function ServiceCard({ consumerId, consumerName, state, balance }: { consumerId: string; consumerName: string; state: string; balance: number | null }) {
  const { data, isLoading } = useOrders({ consumerId, page: 1, pageSize: 1 });
  const ask = useRequestReconnectionFor();
  const [asking, setAsking] = useState(false);
  const [promising, setPromising] = useState(false);
  const { data: promises } = usePromises(consumerId);
  const waiting = promises?.some((p) => p.status === "Waiting");
  const latest = data?.items[0];
  const order = latest && IN_PROGRESS.includes(latest.status) ? latest : null;
  if (state !== "Active" && state !== "Disconnected") return null;

  return (
    <Card title="Service" extra={order ? <OrderActions order={order} /> : (
      <PermissionGate permission="waterworks:Disconnection:Request">
        {state === "Active"
          ? (
            <div className="flex flex-wrap gap-2">
              {promises && !waiting && (balance === null || balance > 0) && <Button icon={<CalendarOutlined />} disabled={isLoading} onClick={() => setPromising(true)}>Promise to pay</Button>}
              <Button icon={<DisconnectOutlined />} disabled={isLoading} onClick={() => setAsking(true)}>Disconnect</Button>
            </div>
          )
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
      {state === "Active" && promises && <ConsumerPromises promises={promises} />}
      <PromiseModal consumer={promising ? { id: consumerId, name: consumerName, owed: balance } : null} onClose={() => setPromising(false)} />
      <DisconnectionApplicationModal open={asking} consumer={{ id: consumerId, name: consumerName }} onClose={() => setAsking(false)} />
    </Card>
  );
}

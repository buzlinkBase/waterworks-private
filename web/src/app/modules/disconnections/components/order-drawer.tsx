import { Drawer, Steps, Typography } from "antd";
import { Link } from "@tanstack/react-router";
import { useCurrency } from "@/shared/hooks/use-currency";
import type { Order } from "../models/disconnection.model";
import { orderSteps } from "../utils/order-steps";
import { OrderActions } from "./order-actions";

export function OrderSteps({ order }: { order: Order }) {
  const currency = useCurrency();
  return (
    <Steps orientation="vertical" size="small"
      items={orderSteps(order, currency).map((s) => ({
        status: s.status, title: s.title,
        content: <div className="pb-2">{s.lines.map((line, i) => <Typography.Text key={i} type="secondary" className="block">{line}</Typography.Text>)}</div>,
      }))} />
  );
}

/** One work order from start to end, with the buttons of the step it is at. */
export function OrderDrawer({ order, onClose }: { order: Order | null; onClose: () => void }) {
  return (
    <Drawer open={order !== null} onClose={onClose} title={order && `${order.orderNumber} · ${order.consumerName}`} extra={order && <OrderActions order={order} />}>
      {order && (
        <>
          <p className="mb-4"><Link to="/consumers/$id" params={{ id: order.consumerId }}>Account {order.accountNo}</Link>{order.address ? ` · ${order.address}` : ""}</p>
          <OrderSteps order={order} />
        </>
      )}
    </Drawer>
  );
}

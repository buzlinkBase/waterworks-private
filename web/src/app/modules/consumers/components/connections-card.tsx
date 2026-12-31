import { useState } from "react";
import { Card, Modal, Popconfirm, Space, Table, Tag, Typography } from "antd";
import { DisconnectOutlined, LinkOutlined } from "@ant-design/icons";
import { Link } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { STATE_COLOR } from "../constants/label.const";
import { useLinkConnection, useUnlinkConnection } from "../hooks/use-consumer-queries";
import type { ConnectionItem, ConsumerDetail } from "../models/consumer.model";
import { AddConnectionButton } from "./add-connection-button";
import { ConsumerSelect } from "./consumer-select";

/** The other accounts of the same owner. Each connection is an account of its own, with its own meter and bills. */
export function ConnectionsCard({ consumer }: { consumer: ConsumerDetail }) {
  const currency = useCurrency();
  const unlink = useUnlinkConnection();
  const [linking, setLinking] = useState(false);
  // An API not updated yet does not send the list.
  const { connections = [], balance } = consumer;
  const total = balance === null ? null : connections.reduce((sum, c) => sum + (c.balance ?? 0), balance);

  return (
    <Card
      title="Connections"
      className="[&_.ant-card-extra]:ms-0! [&_.ant-card-extra]:py-2 [&_.ant-card-head-title]:flex-none! [&_.ant-card-head-title]:py-2 [&_.ant-card-head-wrapper]:flex-wrap [&_.ant-card-head-wrapper]:justify-between [&_.ant-card-head-wrapper]:gap-x-4"
      extra={
        <Space wrap>
          <PermissionGate permission="waterworks:Consumer:Edit">
            <Button icon={<LinkOutlined />} onClick={() => setLinking(true)}>Link an account</Button>
          </PermissionGate>
          <AddConnectionButton consumerId={consumer.id} />
        </Space>
      }
    >
      {connections.length === 0 ? (
        <Typography.Text type="secondary">No other account is linked to this owner.</Typography.Text>
      ) : (
        <>
          <Table<ConnectionItem>
            rowKey="id" size="small" pagination={false} dataSource={connections} scroll={{ x: "max-content" }}
            columns={[
              { title: "Account no.", dataIndex: "accountNo", render: (v: string, row) => <Link to="/consumers/$id" params={{ id: row.id }}>{v}</Link> },
              { title: "Name", dataIndex: "name" },
              { title: "Address", dataIndex: "address", render: (v: string | null) => v ?? "—" },
              { title: "Class", dataIndex: "classificationName" },
              { title: "Meter", dataIndex: "meterNo", render: (v: string | null) => v ?? "—" },
              { title: "Status", dataIndex: "state", render: (v: string) => <Tag color={STATE_COLOR[v]}>{v}</Tag> },
              ...(total === null ? [] : [{ title: "Balance", dataIndex: "balance", align: "right" as const, render: (v: number | null) => formatMoney(v, currency) }]),
              {
                title: "", key: "unlink", width: 56,
                render: (_, row) => (
                  <PermissionGate permission="waterworks:Consumer:Edit">
                    <Popconfirm title={`Unlink account ${row.accountNo}?`} description="Its bills and balance don't change." okText="Unlink" onConfirm={() => unlink.mutateAsync({ id: row.id, body: undefined })}>
                      <span><IconAction title="Unlink" icon={<DisconnectOutlined />} write /></span>
                    </Popconfirm>
                  </PermissionGate>
                ),
              },
            ]}
          />
          {total !== null && (
            <div className="mt-3 text-right">
              <Typography.Text type="secondary">Total balance, this account included: </Typography.Text>
              <Typography.Text strong>{formatMoney(total, currency)}</Typography.Text>
            </div>
          )}
        </>
      )}
      <LinkAccountModal open={linking} consumer={consumer} linkedIds={connections.map((c) => c.id)} onClose={() => setLinking(false)} />
    </Card>
  );
}

function LinkAccountModal({ open, consumer, linkedIds, onClose }: { open: boolean; consumer: ConsumerDetail; linkedIds: string[]; onClose: () => void }) {
  const link = useLinkConnection();
  const [otherId, setOtherId] = useState<string | null>(null);
  return (
    <Modal
      open={open} title="Link an account" okText="Link" onCancel={onClose} afterClose={() => setOtherId(null)}
      okButtonProps={{ disabled: !otherId, loading: link.isPending }}
      onOk={async () => { if (!otherId) return; await link.mutateAsync({ id: consumer.id, body: otherId }); onClose(); }}
    >
      <Typography.Paragraph type="secondary">
        Choose another account of {consumer.name}. Accounts already linked to it are linked here too. Each keeps its own bills and balance.
      </Typography.Paragraph>
      <ConsumerSelect className="w-full" value={otherId} onChange={setOtherId} excludeIds={[consumer.id, ...linkedIds]} />
    </Modal>
  );
}

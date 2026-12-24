import { useState } from "react";
import { Card, Table, Tag } from "antd";
import { EditOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ActiveTag } from "@/shared/components/active-tag";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useFees } from "../hooks/use-application-queries";
import type { Fee } from "../models/application.model";
import { FeeModal } from "./fee-modal";

/** What new connections pay: a tab of Charges. */
export function FeeSchedule() {
  const currency = useCurrency();
  const { data, isLoading } = useFees();
  const [editing, setEditing] = useState<Fee | null | undefined>(undefined);
  return (
    <Card title="What a new connection pays" extra={<PermissionGate permission="waterworks:Service Application:Manage"><Button type="primary" onClick={() => setEditing(null)}>New fee</Button></PermissionGate>}>
      <Table<Fee> rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={false}
        locale={{ emptyText: "No fees yet. Add the connection fee, the meter and any deposit that new connections pay." }}
        columns={[
          { title: "Code", dataIndex: "code" },
          { title: "Name", dataIndex: "name" },
          { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Kind", dataIndex: "isDeposit", render: (v: boolean) => (v ? <Tag color="purple">Deposit</Tag> : <Tag>Fee</Tag>) },
          { title: "For", dataIndex: "classificationName", render: (v: string | null) => v ?? "Everyone" },
          { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
          { title: "", key: "a", render: (_, f) => <PermissionGate permission="waterworks:Service Application:Manage"><IconAction title="Change" icon={<EditOutlined />} write onClick={() => setEditing(f)} /></PermissionGate> },
        ]} />
      <FeeModal open={editing !== undefined} fee={editing ?? null} onClose={() => setEditing(undefined)} />
    </Card>
  );
}

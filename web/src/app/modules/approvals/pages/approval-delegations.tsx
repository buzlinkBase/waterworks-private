import { useState } from "react";
import { Card, DatePicker, Form, Modal, Select, Tag } from "antd";
import dayjs from "dayjs";
import { DeleteOutlined } from "@ant-design/icons";
import { ConfirmAction } from "@onepunch/ui/components/confirm-action/confirm-action";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { PageHeader } from "@/shared/components/page-header";
import { useApprovalOptions, useDelegate, useDelegations, useRemoveDelegation } from "../hooks/use-approval-queries";
import { APPROVE_PERMISSIONS, type Delegation } from "../models/approval.model";

export default function ApprovalDelegationsPage() {
  const { data, isLoading } = useDelegations();
  const remove = useRemoveDelegation();
  const canDelegate = useHasPermission(...APPROVE_PERMISSIONS, "waterworks:Location Settings:Edit");
  const [adding, setAdding] = useState(false);
  return (
    <>
      <PageHeader title="Delegations" subtitle="Hand your approvals to someone else while you are away."
        actions={canDelegate && <Button type="primary" onClick={() => setAdding(true)}>New delegation</Button>} />
      <Card>
        <FitTable<Delegation> rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 25, hideOnSinglePage: true }}
          locale={{ emptyText: "No delegations." }}
          columns={[
            { title: "From", dataIndex: "fromName" },
            { title: "To", dataIndex: "toName" },
            { title: "Start", dataIndex: "startDate", render: (v: string) => dayjs(v).format("MMM D, YYYY") },
            { title: "End", dataIndex: "endDate", render: (v: string) => dayjs(v).format("MMM D, YYYY") },
            { title: "Now", key: "n", render: (_, d) => (d.active ? <Tag color="green">Active</Tag> : "—") },
            {
              title: "", key: "a", render: (_, d) => d.canRemove && (
                <ConfirmAction verb="Remove" subject="delegation" onConfirm={() => remove.mutate(d.id)}><span><IconAction title="Remove" icon={<DeleteOutlined />} danger write /></span></ConfirmAction>
              ),
            },
          ]} />
      </Card>
      {adding && <DelegationModal onClose={() => setAdding(false)} />}
    </>
  );
}

interface Values { fromUserId?: string; toUserId: string; startDate: dayjs.Dayjs; endDate: dayjs.Dayjs }

function DelegationModal({ onClose }: { onClose: () => void }) {
  const [form] = Form.useForm<Values>();
  const manages = useHasPermission("waterworks:Location Settings:Edit");
  const { data: options } = useApprovalOptions();
  const delegate = useDelegate();
  const people = (options?.members ?? []).filter((m) => m.types.length > 0).map((m) => ({ value: m.userId, label: m.name }));

  const submit = async (v: Values) => {
    await delegate.mutateAsync({ fromUserId: v.fromUserId ?? null, toUserId: v.toUserId, startDate: v.startDate.format("YYYY-MM-DD"), endDate: v.endDate.format("YYYY-MM-DD") });
    onClose();
  };

  return (
    <Modal open title="New delegation" okText="Delegate" onCancel={onClose} onOk={() => form.submit()} okButtonProps={{ loading: delegate.isPending }}>
      <Form form={form} layout="vertical" initialValues={{ startDate: dayjs() }} onFinish={submit}>
        {manages && (
          <Form.Item name="fromUserId" label="Whose approvals" extra="Yours if left empty."><Select allowClear showSearch optionFilterProp="label" options={people} /></Form.Item>
        )}
        <Form.Item name="toUserId" label="Delegate to" rules={[{ required: true, message: "Choose who" }]}><Select showSearch optionFilterProp="label" options={people} /></Form.Item>
        <div className="grid gap-3 sm:grid-cols-2">
          <Form.Item name="startDate" label="Start" rules={[{ required: true, message: "Choose the first day" }]}><DatePicker className="w-full" /></Form.Item>
          <Form.Item name="endDate" label="End" rules={[{ required: true, message: "Choose the last day" }]}>
            <DatePicker className="w-full" disabledDate={(d) => d.isBefore(dayjs(), "day")} />
          </Form.Item>
        </div>
      </Form>
    </Modal>
  );
}

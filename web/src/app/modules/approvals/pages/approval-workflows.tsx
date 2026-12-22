import { useState } from "react";
import { useNavigate } from "@tanstack/react-router";
import { DeleteOutlined, EditOutlined } from "@ant-design/icons";
import { Card, Form, InputNumber, Spin, Switch, Tag } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ConfirmAction } from "@onepunch/ui/components/confirm-action/confirm-action";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import {
  useApprovalRules, useDeleteWorkflow, useSaveApprovalRules, useSetWorkflowActive, useWorkflows,
} from "../hooks/use-approval-queries";
import { APPROVAL_TYPES, type ApprovalRules, type ApprovalType, type Workflow } from "../models/approval.model";

const EDIT = "waterworks:Location Settings:Edit";

export default function ApprovalWorkflowsPage() {
  const currency = useCurrency();
  const canEdit = useHasPermission(EDIT);
  const { data, isLoading } = useWorkflows();
  const setActive = useSetWorkflowActive();
  const remove = useDeleteWorkflow();
  const navigate = useNavigate();
  return (
    <>
      <PageHeader title="Approval workflows" subtitle="Who approves what, step by step. Without a workflow, one person with the permission approves."
        actions={<PermissionGate permission={EDIT}><Button type="primary" onClick={() => void navigate({ to: "/approvals/workflows/new" })}>New workflow</Button></PermissionGate>} />
      <SettingsCard />
      <Card>
        <FitTable<Workflow> rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={false}
          locale={{ emptyText: "No workflows yet. One approval is enough for every request." }}
          columns={[
            { title: "For", dataIndex: "type", render: (v: ApprovalType) => APPROVAL_TYPES.find((t) => t.value === v)?.label },
            { title: "Name", dataIndex: "name" },
            { title: "From amount", dataIndex: "minAmount", align: "right", render: (v: number) => (v > 0 ? formatMoney(v, currency) : "Any") },
            { title: "Steps", key: "s", render: (_, w) => w.steps.length },
            { title: "Waiting", dataIndex: "waiting", render: (v: number) => (v > 0 ? <Tag color="gold">{v}</Tag> : "—") },
            { title: "Active", key: "a", render: (_, w) => <Switch checked={w.isActive} disabled={!canEdit} onChange={(isActive) => setActive.mutate({ id: w.id, isActive })} /> },
            {
              title: "", key: "x", render: (_, w) => (
                <PermissionGate permission={EDIT}>
                  <RowActions>
                    <IconAction title={w.waiting > 0 ? "Requests are waiting on it: switch it off and add a new one" : "Edit"} icon={<EditOutlined />} write disabled={w.waiting > 0} onClick={() => void navigate({ to: "/approvals/workflows/$id", params: { id: w.id } })} />
                    <ConfirmAction verb="Delete" subject="workflow" onConfirm={() => remove.mutate(w.id)}>
                      <IconAction title={w.waiting > 0 ? "Requests are waiting on it" : "Delete"} icon={<DeleteOutlined />} danger write disabled={w.waiting > 0} />
                    </ConfirmAction>
                  </RowActions>
                </PermissionGate>
              ),
            },
          ]} />
      </Card>
    </>
  );
}

function SettingsCard() {
  const { data } = useApprovalRules();
  return data ? <SettingsForm key={JSON.stringify(data)} initial={data} /> : <Spin />;
}

function SettingsForm({ initial }: { initial: ApprovalRules }) {
  const save = useSaveApprovalRules();
  const [rules, setRules] = useState(initial);
  const canEdit = useHasPermission(EDIT);
  return (
    <Card className="mb-4" size="small" title="Settings">
      <Form layout="vertical">
        <Form.Item label="Let Owners and Admins decide any approval step"
          extra="When on, an Owner or Admin who may approve that kind of request can approve or reject any step, even if they aren't an approver on it and even their own request. The decision completes the step.">
          <Switch checked={rules.ownerAdminOverride} disabled={!canEdit} onChange={(v) => setRules({ ...rules, ownerAdminOverride: v })} />
        </Form.Item>
        <Form.Item label="A request is overdue after (hours)" extra="Overdue requests are marked and listed first in the approvals inbox.">
          <InputNumber min={1} max={720} precision={0} disabled={!canEdit} value={rules.reminderHours} onChange={(v) => setRules({ ...rules, reminderHours: v ?? 48 })} />
        </Form.Item>
        <PermissionGate permission={EDIT}>
          <Button type="primary" loading={save.isPending} onClick={() => save.mutate(rules)}>Save settings</Button>
        </PermissionGate>
      </Form>
    </Card>
  );
}


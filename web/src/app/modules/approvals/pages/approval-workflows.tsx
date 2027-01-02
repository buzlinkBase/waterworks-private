import { useNavigate } from "@tanstack/react-router";
import { DeleteOutlined, EditOutlined } from "@ant-design/icons";
import { Card, Switch, Tag } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ConfirmAction } from "@onepunch/ui/components/confirm-action/confirm-action";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { SettingsLink } from "@/app/modules/settings/components/settings-link";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import {
  useDeleteWorkflow, useSetWorkflowActive, useWorkflows,
} from "../hooks/use-approval-queries";
import { APPROVAL_TYPES, type ApprovalType, type Workflow } from "../models/approval.model";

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
        actions={<><SettingsLink section="approvals" /><PermissionGate permission={EDIT}><Button type="primary" onClick={() => void navigate({ to: "/approvals/workflows/new" })}>New workflow</Button></PermissionGate></>} />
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
                      <span><IconAction title={w.waiting > 0 ? "Requests are waiting on it" : "Delete"} icon={<DeleteOutlined />} danger write disabled={w.waiting > 0} /></span>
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

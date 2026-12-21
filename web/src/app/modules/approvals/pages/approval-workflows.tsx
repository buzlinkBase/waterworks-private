import { useState } from "react";
import { Card, Checkbox, Form, Input, InputNumber, Modal, Popconfirm, Select, Spin, Switch, Tag } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import {
  useApprovalOptions, useApprovalRules, useDeleteWorkflow, useSaveApprovalRules, useSaveWorkflow, useSetWorkflowActive, useWorkflows,
} from "../hooks/use-approval-queries";
import { APPROVAL_TYPES, type ApprovalOptions, type ApprovalRules, type ApprovalType, type Approver, type Workflow, type WorkflowStep } from "../models/approval.model";

const EDIT = "waterworks:Location Settings:Edit";

export default function ApprovalWorkflowsPage() {
  const currency = useCurrency();
  const canEdit = useHasPermission(EDIT);
  const { data, isLoading } = useWorkflows();
  const { data: options } = useApprovalOptions();
  const setActive = useSetWorkflowActive();
  const remove = useDeleteWorkflow();
  const [editing, setEditing] = useState<Workflow | "new" | null>(null);
  return (
    <>
      <PageHeader title="Approval workflows" subtitle="Who approves what, step by step. Without a workflow, one person with the permission approves."
        actions={<PermissionGate permission={EDIT}><Button type="primary" onClick={() => setEditing("new")}>New workflow</Button></PermissionGate>} />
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
                  <span className="flex gap-2">
                    <Button size="small" disabled={w.waiting > 0} title={w.waiting > 0 ? "Requests are waiting on it: switch it off and add a new one" : undefined} onClick={() => setEditing(w)}>Edit</Button>
                    <Popconfirm title="Delete this workflow?" onConfirm={() => remove.mutate(w.id)}>
                      <Button size="small" danger disabled={w.waiting > 0}>Delete</Button>
                    </Popconfirm>
                  </span>
                </PermissionGate>
              ),
            },
          ]} />
      </Card>
      {editing && options && <WorkflowModal workflow={editing === "new" ? null : editing} options={options} onClose={() => setEditing(null)} />}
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

// The form holds each approver as one value: "permission:Approve", "role:Cashier" or "user:<id>".
type StepValues = Omit<WorkflowStep, "approvers"> & { approvers: string[] };
interface Values { type: ApprovalType; name: string; minAmount: number; isActive: boolean; steps: StepValues[] }

const NEW_STEP: StepValues = {
  name: null, minApprovals: 1, noteRequired: false, remindAfterHours: null, remindRepeatHours: null, escalateAfterHours: null, escalateToUserId: null, approvers: [],
};

const toValue = (a: Approver) => (a.kind === "Role" ? `role:${a.roleName}` : a.kind === "Person" ? `user:${a.userId}` : `permission:${a.permissionAction}`);

function toApprover(value: string): Approver {
  const [kind, rest] = [value.slice(0, value.indexOf(":")), value.slice(value.indexOf(":") + 1)];
  return {
    kind: kind === "role" ? "Role" : kind === "user" ? "Person" : "Permission",
    roleName: kind === "role" ? rest : null,
    userId: kind === "user" ? rest : null,
    permissionAction: kind === "permission" ? rest : null,
  };
}

function WorkflowModal({ workflow, options, onClose }: { workflow: Workflow | null; options: ApprovalOptions; onClose: () => void }) {
  const [form] = Form.useForm<Values>();
  const save = useSaveWorkflow();
  const type = Form.useWatch("type", form) ?? workflow?.type ?? "Memo";
  const hasAmount = APPROVAL_TYPES.find((t) => t.value === type)!.hasAmount;
  const people = options.members.filter((m) => m.types.includes(type));
  const approverOptions = [
    {
      label: "By permission",
      options: [
        { value: "permission:Approve", label: "Anyone who can approve" },
        ...(type === "Memo" ? [{ value: "permission:ApproveLarge", label: "Anyone who can approve large amounts" }] : []),
      ],
    },
    { label: "Roles", options: options.roles.map((r) => ({ value: `role:${r}`, label: r })) },
    { label: "People", options: people.map((m) => ({ value: `user:${m.userId}`, label: m.name })) },
  ];
  const initial: Values = workflow
    ? { ...workflow, steps: workflow.steps.map((s) => ({ ...s, approvers: s.approvers.map(toValue) })) }
    : { type: "Memo", name: "", minAmount: 0, isActive: true, steps: [NEW_STEP] };

  const submit = async (values: Values) => {
    await save.mutateAsync({
      id: workflow?.id ?? null,
      body: { ...values, minAmount: values.minAmount ?? 0, steps: values.steps.map((s) => ({ ...s, approvers: s.approvers.map(toApprover) })) },
    });
    onClose();
  };

  return (
    <Modal open width={720} title={workflow ? "Edit workflow" : "New workflow"} okText="Save" onCancel={onClose} onOk={() => form.submit()} okButtonProps={{ loading: save.isPending }}>
      <Form form={form} layout="vertical" initialValues={initial} onFinish={submit}>
        <div className="grid gap-3 sm:grid-cols-2">
          <Form.Item name="type" label="For">
            <Select disabled={!!workflow} options={APPROVAL_TYPES} onChange={() => form.setFieldValue("steps", [NEW_STEP])} />
          </Form.Item>
          <Form.Item name="name" label="Name" rules={[{ required: true, message: "Name the workflow" }]}><Input maxLength={100} /></Form.Item>
          <Form.Item name="minAmount" label="Applies from this amount" extra="0 applies to any amount. The highest matching workflow wins." hidden={!hasAmount}>
            <InputNumber className="w-full" min={0} precision={2} />
          </Form.Item>
          <Form.Item name="isActive" label="Active" valuePropName="checked"><Switch /></Form.Item>
        </div>
        <Form.List name="steps">
          {(fields, { add, remove }) => (
            <>
              {fields.map((field) => (
                <Card key={field.key} size="small" className="mb-3" title={`Step ${field.name + 1}`}
                  extra={fields.length > 1 && <Button size="small" danger onClick={() => remove(field.name)}>Remove</Button>}>
                  <Form.Item name={[field.name, "name"]} label="Step name (optional)"><Input maxLength={100} /></Form.Item>
                  <Form.Item name={[field.name, "approvers"]} label="Approvers" rules={[{ required: true, message: "Choose who approves" }]}>
                    <Select mode="multiple" optionFilterProp="label" options={approverOptions} />
                  </Form.Item>
                  <div className="grid gap-3 sm:grid-cols-2">
                    <Form.Item name={[field.name, "minApprovals"]} label="Approvals needed"><InputNumber className="w-full" min={1} max={10} precision={0} /></Form.Item>
                    <Form.Item name={[field.name, "noteRequired"]} valuePropName="checked" label="Note"><Checkbox>Required when approving</Checkbox></Form.Item>
                    <Form.Item name={[field.name, "remindAfterHours"]} label="Remind after (hours)"><InputNumber className="w-full" min={1} max={720} precision={0} /></Form.Item>
                    <Form.Item name={[field.name, "remindRepeatHours"]} label="Then every (hours)"><InputNumber className="w-full" min={1} max={720} precision={0} /></Form.Item>
                    <Form.Item name={[field.name, "escalateAfterHours"]} label="Escalate after (hours)"><InputNumber className="w-full" min={1} max={720} precision={0} /></Form.Item>
                    <Form.Item name={[field.name, "escalateToUserId"]} label="Escalate to">
                      <Select allowClear showSearch optionFilterProp="label" options={people.map((m) => ({ value: m.userId, label: m.name }))} />
                    </Form.Item>
                  </div>
                </Card>
              ))}
              {fields.length < 10 && <Button onClick={() => add(NEW_STEP)}>Add step</Button>}
            </>
          )}
        </Form.List>
      </Form>
    </Modal>
  );
}

import { useState } from "react";
import { Alert, Card, Checkbox, Collapse, Form, Input, InputNumber, Select, Space, Switch, Tag, Tooltip, Typography, type FormInstance } from "antd";
import { ArrowDownOutlined, ArrowUpOutlined, BellOutlined, DeleteOutlined, FormOutlined, PlusOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { useSaveWorkflow } from "../hooks/use-approval-queries";
import { APPROVAL_TYPES, type ApprovalOptions, type ApprovalType, type Approver, type Workflow, type WorkflowStep } from "../models/approval.model";

// The form holds each approver as one value: "permission:Approve", "role:Cashier" or "user:<id>".
// uid is only for the editor (which panel is open, where an error is); it is never sent.
type StepValues = Omit<WorkflowStep, "approvers"> & { approvers: string[]; uid: string };
interface Values { type: ApprovalType; name: string; minAmount: number; isActive: boolean; steps: StepValues[] }

const newStep = (): StepValues => ({
  uid: crypto.randomUUID(), name: null, minApprovals: 1, noteRequired: false, remindAfterHours: null, remindRepeatHours: null, escalateAfterHours: null, escalateToUserId: null, approvers: [],
});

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

const MAX_STEPS = 10;

interface FormProps { workflow: Workflow | null; options: ApprovalOptions; onDone: () => void; onCancel: () => void }

/** The whole workflow on one page: what it is for, then its steps, with Save kept in view at the foot. */
export function WorkflowForm({ workflow, options, onDone, onCancel }: FormProps) {
  const [form] = Form.useForm<Values>();
  const save = useSaveWorkflow();
  const type = Form.useWatch("type", form) ?? workflow?.type ?? "Memo";
  const hasAmount = APPROVAL_TYPES.find((t) => t.value === type)!.hasAmount;
  const people = options.members.filter((m) => m.types.includes(type));
  const approverGroups = [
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
  const [initial] = useState<Values>(() => workflow
    ? { ...workflow, steps: workflow.steps.map((s) => ({ ...s, uid: crypto.randomUUID(), approvers: s.approvers.map(toValue) })) }
    : { type: "Memo", name: "", minAmount: 0, isActive: true, steps: [newStep()] });
  // A single step opens straight away; several start folded so the whole route reads at a glance.
  const [open, setOpen] = useState<string[]>(() => (initial.steps.length === 1 ? [initial.steps[0].uid] : []));
  const locked = (workflow?.waiting ?? 0) > 0;

  const submit = async (values: Values) => {
    await save.mutateAsync({
      id: workflow?.id ?? null,
      body: { ...values, minAmount: values.minAmount ?? 0, steps: values.steps.map(({ uid: _uid, ...s }) => ({ ...s, approvers: s.approvers.map(toApprover) })) },
    });
    onDone();
  };

  return (
    <Form form={form} layout="vertical" initialValues={initial} onFinish={submit} disabled={locked}
      // Fold open every step that has something to fix, so the error isn't hidden in a closed panel.
      onFinishFailed={({ errorFields }) => {
        const bad = errorFields.filter((f) => f.name[0] === "steps").map((f) => form.getFieldValue(["steps", f.name[1] as number, "uid"]) as string);
        if (bad.length) setOpen((current) => [...new Set([...current, ...bad])]);
      }}>
      {locked && <Alert className="mb-4" type="warning" showIcon message={`${workflow!.waiting} request${workflow!.waiting === 1 ? " is" : "s are"} waiting on this workflow, so it can't be changed. Switch it off and add a new one.`} />}
      <Card title="About this workflow" className="mb-4">
        <div className="grid gap-x-4 sm:grid-cols-2">
          <Form.Item name="type" label="For">
            <Select disabled={!!workflow} options={APPROVAL_TYPES} onChange={() => { const step = newStep(); form.setFieldValue("steps", [step]); setOpen([step.uid]); }} />
          </Form.Item>
          <Form.Item name="name" label="Name" rules={[{ required: true, message: "Name the workflow" }]}><Input maxLength={100} placeholder="For example Large purchases" /></Form.Item>
          <Form.Item name="minAmount" label="Applies from this amount" extra="0 applies to any amount. The highest matching workflow wins." hidden={!hasAmount}>
            <InputNumber className="w-full" min={0} precision={2} />
          </Form.Item>
          <Form.Item name="isActive" label="Active" valuePropName="checked" extra="Switch it off to stop using it without deleting it."><Switch /></Form.Item>
        </div>
      </Card>
      <Card title="Steps">
        <Form.List name="steps">
          {(fields, ops) => <StepsEditor form={form} fields={fields} ops={ops} open={open} setOpen={setOpen} approverGroups={approverGroups} people={people} />}
        </Form.List>
      </Card>
      <div className="sticky bottom-0 z-10 -mx-1 mt-4 flex justify-end gap-2 border-t border-(--ant-color-border-secondary) bg-(--ant-color-bg-layout) px-1 py-3">
        <Button onClick={onCancel} disabled={false}>Cancel</Button>
        <Button type="primary" loading={save.isPending} disabled={locked} onClick={() => form.submit()}>Save workflow</Button>
      </div>
    </Form>
  );
}

interface StepsEditorProps {
  form: FormInstance<Values>;
  fields: { key: number; name: number }[];
  ops: { add: (value?: StepValues) => void; remove: (index: number) => void; move: (from: number, to: number) => void };
  open: string[];
  setOpen: (keys: string[]) => void;
  approverGroups: { label: string; options: { value: string; label: string }[] }[];
  people: { userId: string; name: string }[];
}

/** The steps of a workflow, one folding panel each: the header says what the step does, the body is where it is changed. */
function StepsEditor({ form, fields, ops, open, setOpen, approverGroups, people }: StepsEditorProps) {
  const steps = (Form.useWatch("steps", form) ?? []) as StepValues[];
  const labels = new Map(approverGroups.flatMap((g) => g.options).map((o) => [o.value, o.label]));
  const allOpen = steps.length > 0 && steps.every((s) => open.includes(s.uid));

  const addStep = () => { const step = newStep(); ops.add(step); setOpen([...open, step.uid]); };
  const removeStep = (index: number) => { const uid = steps[index]?.uid; ops.remove(index); if (uid) setOpen(open.filter((k) => k !== uid)); };

  return (
    <>
      <div className="mb-2 flex items-center justify-between">
        <div>
          <Typography.Text strong>Steps</Typography.Text>
          <Typography.Text type="secondary" className="ml-2 text-xs">A request goes through them in this order. Each step must be approved before the next.</Typography.Text>
        </div>
        {fields.length > 1 && <Button type="link" size="small" onClick={() => setOpen(allOpen ? [] : steps.map((s) => s.uid))}>{allOpen ? "Collapse all" : "Expand all"}</Button>}
      </div>
      <Collapse activeKey={open} onChange={(keys) => setOpen(keys as string[])} className="mb-3"
        items={fields.map((field, index) => {
          const step = steps[index];
          const chosen = step?.approvers ?? [];
          const reminders = !!(step?.remindAfterHours || step?.remindRepeatHours || step?.escalateAfterHours);
          return {
            key: step?.uid ?? String(field.key),
            forceRender: true, // so a folded step is still validated and its values still submitted
            label: (
              <div className="flex min-w-0 flex-wrap items-center gap-x-2 gap-y-1">
                <span className="font-medium">Step {index + 1}{step?.name ? ` · ${step.name}` : ""}</span>
                {chosen.length === 0
                  ? <Tag color="red" className="m-0">Choose approvers</Tag>
                  : <>
                      {chosen.slice(0, 2).map((v) => <Tag key={v} className="m-0">{labels.get(v) ?? v}</Tag>)}
                      {chosen.length > 2 && <Tag className="m-0">+{chosen.length - 2} more</Tag>}
                    </>}
                {(step?.minApprovals ?? 1) > 1 && <Tag color="blue" className="m-0">{step.minApprovals} approvals</Tag>}
                {step?.noteRequired && <Tag className="m-0" icon={<FormOutlined />}>Note</Tag>}
                {reminders && <Tag className="m-0" icon={<BellOutlined />}>Reminders</Tag>}
              </div>
            ),
            extra: (
              <Space size={2} onClick={(e) => e.stopPropagation()}>
                <Tooltip title="Move up"><Button aria-label="Move step up" size="small" type="text" icon={<ArrowUpOutlined />} disabled={index === 0} onClick={() => ops.move(index, index - 1)} /></Tooltip>
                <Tooltip title="Move down"><Button aria-label="Move step down" size="small" type="text" icon={<ArrowDownOutlined />} disabled={index === fields.length - 1} onClick={() => ops.move(index, index + 1)} /></Tooltip>
                <Tooltip title={fields.length > 1 ? "Remove step" : "A workflow needs at least one step"}>
                  <Button aria-label="Remove step" size="small" type="text" danger icon={<DeleteOutlined />} disabled={fields.length <= 1} onClick={() => removeStep(index)} />
                </Tooltip>
              </Space>
            ),
            children: (
              <>
                <Form.Item name={[field.name, "uid"]} hidden noStyle><Input /></Form.Item>
                <div className="grid gap-x-4 sm:grid-cols-2">
                  <Form.Item name={[field.name, "name"]} label="Step name" extra="Optional. Shown in the approvals inbox."><Input maxLength={100} placeholder="For example Head approval" /></Form.Item>
                  <Form.Item name={[field.name, "minApprovals"]} label="Approvals needed" extra="How many of the approvers must agree."><InputNumber className="w-full" min={1} max={10} precision={0} /></Form.Item>
                </div>
                <Form.Item name={[field.name, "approvers"]} label="Approvers" rules={[{ required: true, message: "Choose who approves" }]}>
                  <Select mode="multiple" optionFilterProp="label" placeholder="Choose people, roles or a permission" options={approverGroups} />
                </Form.Item>
                <Form.Item name={[field.name, "noteRequired"]} valuePropName="checked" className="mb-3"><Checkbox>Require a note when approving</Checkbox></Form.Item>
                <Collapse ghost size="small" defaultActiveKey={reminders ? ["r"] : []}
                  items={[{
                    key: "r", forceRender: true,
                    label: <span><BellOutlined className="mr-2" />Reminders and escalation <Typography.Text type="secondary" className="text-xs">{reminders ? "(set)" : "(none)"}</Typography.Text></span>,
                    children: (
                      <>
                        <Typography.Paragraph type="secondary" className="text-xs">Hours count from when the request reaches this step. Leave empty for none. Escalating opens the step to one more person; it doesn't replace the approvers.</Typography.Paragraph>
                        <div className="grid gap-x-4 sm:grid-cols-3">
                          <Form.Item name={[field.name, "remindAfterHours"]} label="Remind after"><InputNumber className="w-full" min={1} max={720} precision={0} addonAfter="hours" /></Form.Item>
                          <Form.Item name={[field.name, "remindRepeatHours"]} label="Then every"><InputNumber className="w-full" min={1} max={720} precision={0} addonAfter="hours" /></Form.Item>
                          <Form.Item name={[field.name, "escalateAfterHours"]} label="Escalate after"><InputNumber className="w-full" min={1} max={720} precision={0} addonAfter="hours" /></Form.Item>
                        </div>
                        <Form.Item name={[field.name, "escalateToUserId"]} label="Escalate to">
                          <Select allowClear showSearch optionFilterProp="label" placeholder="Choose a person" options={people.map((m) => ({ value: m.userId, label: m.name }))} />
                        </Form.Item>
                      </>
                    ),
                  }]} />
              </>
            ),
          };
        })} />
      {fields.length < MAX_STEPS && <Button type="dashed" icon={<PlusOutlined />} block onClick={addStep}>Add step</Button>}
    </>
  );
}

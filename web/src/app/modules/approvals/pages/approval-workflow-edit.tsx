import { Spin } from "antd";
import { useNavigate, useParams } from "@tanstack/react-router";
import { PageHeader } from "@/shared/components/page-header";
import { WorkflowForm } from "../components/workflow-form";
import { useApprovalOptions, useWorkflows } from "../hooks/use-approval-queries";

/** One approval workflow on its own page: a new one at /approvals/workflows/new, or the one in the address. */
export default function ApprovalWorkflowEditPage() {
  const { id } = useParams({ strict: false }) as { id?: string };
  const navigate = useNavigate();
  const { data: workflows, isLoading } = useWorkflows();
  const { data: options } = useApprovalOptions();
  const back = () => void navigate({ to: "/approvals/workflows" });
  const workflow = id ? (workflows ?? []).find((w) => w.id === id) ?? null : null;

  if (isLoading || !options) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  if (id && !workflow) return <PageHeader title="Workflow not found" subtitle="It may have been deleted. Go back to the list of workflows." actions={<a onClick={back}>Back to workflows</a>} />;

  return (
    <div className="max-w-4xl">
      <PageHeader title={workflow ? `Edit ${workflow.name}` : "New workflow"} subtitle="Who approves what, step by step. A request goes through the steps in order."
        actions={<a onClick={back}>← Back to workflows</a>} />
      <WorkflowForm key={workflow?.id ?? "new"} workflow={workflow} options={options} onDone={back} onCancel={back} />
    </div>
  );
}

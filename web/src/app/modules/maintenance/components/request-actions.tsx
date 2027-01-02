import { useState } from "react";
import { Form, Modal, Select } from "antd";
import { CopyOutlined, EditOutlined, EyeOutlined, LinkOutlined, StopOutlined, ToolOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { RowActions } from "@/shared/components/row-actions";
import { useSettled } from "@/shared/hooks/use-settled";
import { JOB_STATUS_LABEL } from "../constants/label.const";
import { JOB_CREATE, JOB_VIEW, REQUEST_CREATE, REQUEST_RESOLVE } from "../constants/permission.const";
import { useAcknowledge, useAttachRequest, useCloseWithoutAction, useJobOrders, useMarkDuplicate, useServiceRequests, useSimilarProblems } from "../hooks/use-maintenance-queries";
import type { ServiceRequest } from "../models/maintenance.model";
import { JobFormModal } from "./job-form-modal";
import { ReasonModal } from "./reason-modal";
import { ReportProblemModal } from "./report-problem-modal";

type Mode = "edit" | "job" | "attach" | "duplicate" | "none";

/** What is done about a report: a job order, the job that already covers it, or nothing and why. Only while it waits. */
export function RequestActions({ request: r }: { request: ServiceRequest }) {
  const navigate = useNavigate();
  const seen = useAcknowledge();
  const none = useCloseWithoutAction();
  const [mode, setMode] = useState<Mode | null>(null);
  const close = () => setMode(null);
  const seesJobs = useHasPermission(JOB_VIEW);
  if (r.status !== "Open") return null;
  return (
    <>
      <RowActions>
        <PermissionGate permission={JOB_CREATE}><IconAction title="Make a job order" icon={<ToolOutlined />} write onClick={() => setMode("job")} /></PermissionGate>
        <PermissionGate permission={REQUEST_RESOLVE}>
          {seesJobs && <IconAction title="Put under a job that is already out" icon={<LinkOutlined />} write onClick={() => setMode("attach")} />}
          <IconAction title="Same as another report" icon={<CopyOutlined />} write onClick={() => setMode("duplicate")} />
          {!r.acknowledgedAt && <IconAction title="Mark as seen" icon={<EyeOutlined />} write loading={seen.isPending} onClick={() => seen.mutate(r.id)} />}
        </PermissionGate>
        <PermissionGate permission={REQUEST_CREATE}><IconAction title="Correct the report" icon={<EditOutlined />} write onClick={() => setMode("edit")} /></PermissionGate>
        <PermissionGate permission={REQUEST_RESOLVE}><IconAction title="Close without a job" icon={<StopOutlined />} danger write onClick={() => setMode("none")} /></PermissionGate>
      </RowActions>
      <ReportProblemModal open={mode === "edit"} editing={r} onClose={close} />
      <JobFormModal open={mode === "job"} request={r} onClose={close} onSaved={(d) => void navigate({ to: "/job-orders/$id", params: { id: d.job.id } } as never)} />
      <PickModal kind="job" request={r} open={mode === "attach"} onClose={close} />
      <PickModal kind="request" request={r} open={mode === "duplicate"} onClose={close} />
      <ReasonModal open={mode === "none"} title={`Close ${r.requestNumber} without a job`} okText="Close it" loading={none.isPending} onClose={close} onSave={(reason) => none.mutateAsync({ id: r.id, reason })}>
        For example: the leak is inside the house, or nothing was found.
      </ReasonModal>
    </>
  );
}

/** Chooses the job or the report it belongs to: the likely ones first, then whatever is searched for. */
function PickModal({ kind, request: r, open, onClose }: { kind: "job" | "request"; request: ServiceRequest; open: boolean; onClose: () => void }) {
  const attach = useAttachRequest();
  const duplicate = useMarkDuplicate();
  const [id, setId] = useState<string | null>(null);
  const [typed, setTyped] = useState("");
  const search = useSettled(typed) || undefined;
  const similar = useSimilarProblems({ problemTypeId: r.problemTypeId, consumerId: r.consumerId ?? undefined, assetId: r.assetId ?? undefined, ...(r.latitude !== null && r.longitude !== null ? { latitude: r.latitude, longitude: r.longitude } : {}), exceptId: r.id }, open);
  const jobs = useJobOrders({ search, status: "Open", page: 1, pageSize: 20 }, open && kind === "job");
  const requests = useServiceRequests({ search, status: "Open", page: 1, pageSize: 20 }, open && kind === "request");
  const likely = (similar.data ?? []).filter((s) => s.kind === kind).map((s) => ({ value: s.id, label: `${s.number} · ${s.problemType} · ${s.description} (${s.why})` }));
  const others = (kind === "job"
    ? (jobs.data?.items ?? []).map((j) => ({ value: j.id, label: `${j.jobNumber} · ${j.problemType} · ${j.consumerName ?? j.assetName ?? j.address ?? ""} (${JOB_STATUS_LABEL[j.status]})` }))
    : (requests.data?.items ?? []).filter((x) => x.id !== r.id).map((x) => ({ value: x.id, label: `${x.requestNumber} · ${x.problemType} · ${x.consumerName ?? x.assetName ?? x.address ?? ""}` }))
  ).filter((o) => !likely.some((l) => l.value === o.value));
  const isJob = kind === "job";
  return (
    <Modal open={open} title={isJob ? `Put ${r.requestNumber} under a job` : `${r.requestNumber} is the same as`} okText="Save" onCancel={onClose} afterClose={() => { setId(null); setTyped(""); }}
      okButtonProps={{ disabled: !id, loading: attach.isPending || duplicate.isPending }}
      onOk={async () => { await (isJob ? attach.mutateAsync({ id: r.id, jobOrderId: id! }) : duplicate.mutateAsync({ id: r.id, ofId: id! })); onClose(); }}>
      <p className="mt-0 text-gray-500">{isJob ? "It is resolved when that job is closed." : "It is closed as a duplicate. The first report stays open until it is settled."}</p>
      <Form layout="vertical">
        <Form.Item label={isJob ? "Job order" : "First report"} required>
          <Select showSearch filterOption={false} placeholder="Choose, or type to search" value={id ?? undefined} onChange={setId} onSearch={setTyped} loading={jobs.isFetching || requests.isFetching}
            options={[...(likely.length > 0 && !typed ? [{ label: "Likely the same", options: likely }] : []), { label: isJob ? "Open jobs" : "Open reports", options: typed ? [...likely.filter((l) => l.label.toLowerCase().includes(typed.toLowerCase())), ...others] : others }]} />
        </Form.Item>
      </Form>
    </Modal>
  );
}

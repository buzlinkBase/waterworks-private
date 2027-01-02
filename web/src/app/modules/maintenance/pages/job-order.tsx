import { Alert, Card, Checkbox, Col, Descriptions, Progress, Row, Spin, Steps, Table, Tag, Timeline } from "antd";
import { Link, useParams } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatDateTime, formatMoney, formatReading } from "@/shared/utils/format";
import { JobActions } from "../components/job-actions";
import { JobCostsCard } from "../components/job-costs-card";
import { JobLink, PlaceLines, whoHas } from "../components/job-place";
import { DueTag, JobStatusTag, PriorityTag, RequestStatusTag } from "../components/tags";
import { HOLD_LABEL, JOB_KIND_LABEL } from "../constants/label.const";
import { JOB_EXECUTE, MAINTENANCE_VIEW, REQUEST_VIEW } from "../constants/permission.const";
import { useInterruptions, useJobOrder, useSetJobTask } from "../hooks/use-maintenance-queries";
import type { JobCharge, JobOrderDetail, JobRequest } from "../models/maintenance.model";
import { isWorking, stepOf } from "../utils/job-rules";

const hours = (n: number) => `${new Intl.NumberFormat("en-PH", { maximumFractionDigits: 1 }).format(n)} hour${n === 1 ? "" : "s"}`;

/** One job from start to end: where it stands, what to do next, and everything that happened to it. */
export default function JobOrderPage() {
  const { id } = useParams({ strict: false }) as { id: string };
  const { data: detail, isLoading, isError } = useJobOrder(id);
  if (isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  if (isError || !detail) return <Alert type="error" showIcon message="This job order could not be loaded." />;
  const { job } = detail;
  const step = stepOf(job.status);
  return (
    <>
      <PageHeader title={`${job.jobNumber} · ${job.problemType}`}
        subtitle={<span className="inline-flex flex-wrap items-center gap-2"><JobStatusTag status={job.status} /><PriorityTag priority={job.priority} /><Tag className="m-0">{JOB_KIND_LABEL[job.kind]}</Tag><DueTag job={job} /></span>}
        actions={<JobActions detail={detail} />} />
      <div className="flex flex-col gap-4">
        {step !== null && (
          <Card size="small">
            <Steps size="small" responsive current={step} status={job.status === "OnHold" ? "error" : job.status === "Closed" ? "finish" : "process"}
              items={[{ title: "Approval" }, { title: "Ready" }, { title: "Assigned" }, { title: job.status === "OnHold" ? "On hold" : "Work" }, { title: "Check" }, { title: "Closed" }]} />
          </Card>
        )}
        <Notices detail={detail} />
        <Row gutter={[16, 16]}>
          <Col xs={24} xl={15}>
            <div className="flex flex-col gap-4">
              <About detail={detail} />
              <Checklist detail={detail} />
              <JobCostsCard detail={detail} />
              <Outcome detail={detail} />
              <Charges charges={detail.charges} />
              <Requests requests={detail.requests} />
            </div>
          </Col>
          <Col xs={24} xl={9}>
            <Card title="What happened">
              <Timeline items={detail.events.map((e) => ({
                color: e.action === "Sent back" || e.action === "Rejected" || e.action === "Cancelled" ? "red" : e.action === "Note" ? "gray" : "blue",
                children: <><div><strong>{e.action}</strong></div>{e.note && <div className="whitespace-pre-wrap">{e.note}</div>}<div className="text-xs text-gray-500">{formatDateTime(e.at)} · {e.by}</div></>,
              }))} />
            </Card>
          </Col>
        </Row>
      </div>
    </>
  );
}

function Notices({ detail }: { detail: JobOrderDetail }) {
  const { job } = detail;
  const [viewsMaintenance, viewsRequests] = [useHasPermission(MAINTENANCE_VIEW), useHasPermission(REQUEST_VIEW)];
  const { data: off } = useInterruptions({ status: "Open", jobOrderId: job.id, page: 1, pageSize: 5 }, viewsMaintenance || viewsRequests);
  return (
    <>
      {job.status === "ForApproval" && detail.approval && <Alert type="info" showIcon message={`${detail.approval.stepLabel}${detail.approval.waitingFor.length > 0 ? `: waiting for ${detail.approval.waitingFor.join(", ")}` : ""}`} />}
      {job.status === "OnHold" && job.holdReason && <Alert type="warning" showIcon message={`On hold since ${formatDateTime(job.holdStartedAt)}: ${HOLD_LABEL[job.holdReason]}`} description={job.holdNote} />}
      {job.status === "InProgress" && job.reworkCount > 0 && detail.verificationNote && <Alert type="warning" showIcon message="Sent back after the check" description={detail.verificationNote} />}
      {job.status === "Done" && !detail.canVerify && <Alert type="info" showIcon message="Someone else has to check this work before it is closed." />}
      {(job.status === "Rejected" || job.status === "Cancelled") && <Alert type="error" showIcon message={`${job.status} by ${detail.decidedBy} on ${formatDateTime(detail.decidedAt)}`} description={detail.decisionReason} />}
      {job.approvalSkipped && <Alert type="warning" showIcon message="Emergency: this job may go ahead before its cost is approved. It is listed in the report of emergencies started without approval." />}
      {(off?.items ?? []).map((i) => <Alert key={i.id} type="info" showIcon message={<><Link to={"/maintenance/interruptions" as never}>{i.interruptionNumber}</Link>: water off {formatDateTime(i.startsAt)}, expected back {formatDateTime(i.expectedEndAt)}</>} />)}
    </>
  );
}

function About({ detail }: { detail: JobOrderDetail }) {
  const { job } = detail;
  return (
    <Card title="The job">
      <p className="mt-0 whitespace-pre-wrap">{job.description}</p>
      <Descriptions size="small" column={{ xs: 1, md: 2 }}>
        <Descriptions.Item label="Where"><div><PlaceLines {...job} />{job.latitude !== null && job.longitude !== null && <a href={`https://www.google.com/maps/dir/?api=1&destination=${job.latitude},${job.longitude}`} target="_blank" rel="noreferrer">Directions</a>}</div></Descriptions.Item>
        <Descriptions.Item label="Contact">{job.contactName ?? "—"}{job.contactNo && <>{" · "}<a href={`tel:${job.contactNo.replace(/[^\d+]/g, "")}`}>{job.contactNo}</a></>}</Descriptions.Item>
        <Descriptions.Item label="With">{whoHas(job) || "Nobody yet"}</Descriptions.Item>
        <Descriptions.Item label="Scheduled">{formatDate(job.scheduledOn)}</Descriptions.Item>
        <Descriptions.Item label="Reported">{formatDateTime(job.reportedAt)}</Descriptions.Item>
        <Descriptions.Item label="Made by">{job.requestedBy}, {formatDateTime(job.requestedAt)}</Descriptions.Item>
        <Descriptions.Item label="Start by">{formatDateTime(job.responseDueAt)}{job.startedAt && ` · started ${formatDateTime(job.startedAt)}${job.response === "Late" ? " (late)" : ""}`}</Descriptions.Item>
        <Descriptions.Item label="Finish by">{formatDateTime(job.repairDueAt)}{job.doneAt && ` · done ${formatDateTime(job.doneAt)}${job.repair === "Late" ? " (late)" : ""}`}</Descriptions.Item>
        {job.holdHours > 0 && <Descriptions.Item label="On hold">{hours(job.holdHours)} in all</Descriptions.Item>}
        {job.planName && <Descriptions.Item label="Schedule">{job.planName}, due {formatDate(job.planDueOn)}</Descriptions.Item>}
        {detail.meterNo && <Descriptions.Item label="Meter now">{detail.meterNo}</Descriptions.Item>}
        {job.isChargeable && <Descriptions.Item label="Paid by">The consumer</Descriptions.Item>}
        {detail.parent && <Descriptions.Item label="Follows up"><JobLink id={detail.parent.id}>{detail.parent.jobNumber}</JobLink></Descriptions.Item>}
        {detail.followUps.length > 0 && <Descriptions.Item label="Followed up by">{detail.followUps.map((f) => <span key={f.id} className="mr-2"><JobLink id={f.id}>{f.jobNumber}</JobLink></span>)}</Descriptions.Item>}
      </Descriptions>
    </Card>
  );
}

function Checklist({ detail: { job, tasks } }: { detail: JobOrderDetail }) {
  const set = useSetJobTask();
  const mayWork = useHasPermission(JOB_EXECUTE);
  if (tasks.length === 0) return null;
  const done = tasks.filter((t) => t.doneAt).length;
  const may = mayWork && isWorking(job.status);
  return (
    <Card title="Checklist" extra={<Progress className="w-32!" size="small" percent={Math.round((100 * done) / tasks.length)} format={() => `${done}/${tasks.length}`} />}>
      <div className="flex flex-col gap-3">
        {tasks.map((t) => (
          <Checkbox key={t.id} checked={!!t.doneAt} disabled={!may || (set.isPending && set.variables?.body.taskId === t.id)} onChange={(e) => set.mutate({ id: job.id, body: { taskId: t.id, done: e.target.checked } })}>
            {t.description}{t.doneAt && <span className="text-xs text-gray-500"> · {t.doneBy}, {formatDateTime(t.doneAt)}</span>}
          </Checkbox>
        ))}
        {mayWork && !may && done < tasks.length && ["Ready", "Assigned"].includes(job.status) && <span className="text-gray-500">Start the job to tick these.</span>}
      </div>
    </Card>
  );
}

function Outcome({ detail }: { detail: JobOrderDetail }) {
  const currency = useCurrency();
  if (!detail.actionTaken) return null;
  const { job } = detail;
  return (
    <Card title="What was found and done">
      <Descriptions size="small" column={{ xs: 1, md: 2 }}>
        <Descriptions.Item label="Cause">{detail.cause ?? "—"}</Descriptions.Item>
        {job.isLeak && <Descriptions.Item label="Water lost">{detail.waterLost === null ? "No estimate" : `${formatReading(detail.waterLost)} m³`}</Descriptions.Item>}
        <Descriptions.Item label="Done" span={2}><span className="whitespace-pre-wrap">{detail.actionTaken}</span></Descriptions.Item>
        {detail.doneBy && <Descriptions.Item label="Recorded by">{detail.doneBy}, {formatDateTime(job.doneAt)}</Descriptions.Item>}
        {detail.workHours !== null && <Descriptions.Item label="Time">{hours(detail.workHours)} of work, {hours(detail.repairHours ?? 0)} since it was reported</Descriptions.Item>}
        {detail.newMeterNo && <Descriptions.Item label="Meter">{detail.oldMeterNo ? `${detail.oldMeterNo} (last reading ${formatReading(detail.oldMeterReading)}) replaced by ` : "Fitted "}{detail.newMeterNo}{detail.meterLastCharge ? `. Last usage charged: ${formatMoney(detail.meterLastCharge, currency)}` : ""}</Descriptions.Item>}
        {job.verifiedAt && <Descriptions.Item label="Checked by">{detail.verifiedBy}, {formatDateTime(job.verifiedAt)}{detail.verificationNote && `: ${detail.verificationNote}`}</Descriptions.Item>}
        {job.reworkCount > 0 && <Descriptions.Item label="Sent back">{job.reworkCount} time{job.reworkCount === 1 ? "" : "s"}</Descriptions.Item>}
      </Descriptions>
    </Card>
  );
}

function Charges({ charges }: { charges: JobCharge[] }) {
  const currency = useCurrency();
  if (charges.length === 0) return null;
  const standing = (c: JobCharge) => {
    if (c.cancelledAt) return <><Tag>Taken back</Tag><div className="text-gray-500">{c.cancelledBy}: {c.cancelReason}</div></>;
    if (c.bills) return `${c.billed} of ${c.bills} installments on bills`;
    return c.unpaid === 0 ? <Tag color="green">Paid</Tag> : `${formatMoney(c.unpaid, currency)} unpaid`;
  };
  return (
    <Card title="Charged to the consumer">
      <Table<JobCharge> size="small" rowKey="id" pagination={false} scroll={{ x: "max-content" }} dataSource={charges} columns={[
        { title: "Date", dataIndex: "chargedOn", render: formatDate },
        { title: "For", dataIndex: "description" },
        { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
        { title: "Standing", key: "s", render: (_, c) => standing(c) },
        { title: "By", dataIndex: "chargedBy" },
      ]} />
    </Card>
  );
}

function Requests({ requests }: { requests: JobRequest[] }) {
  const mayOpen = useHasPermission(REQUEST_VIEW);
  if (requests.length === 0) return null;
  return (
    <Card title={`Reported by ${requests.length === 1 ? "one person" : `${requests.length} people`}`}>
      <Table<JobRequest> size="small" rowKey="id" pagination={false} scroll={{ x: "max-content" }} dataSource={requests} columns={[
        { title: "No.", dataIndex: "requestNumber", render: (v: string, r) => (mayOpen ? <Link to={"/service-requests" as never} search={{ request: r.id } as never}>{v}</Link> : v) },
        { title: "By", dataIndex: "reporterName", render: (v: string, r) => <>{v}{r.reporterContact && <div className="text-gray-500">{r.reporterContact}</div>}</> },
        { title: "When", dataIndex: "reportedAt", render: formatDateTime },
        { title: "What was seen", dataIndex: "description" },
        { title: "Status", dataIndex: "status", render: (v: JobRequest["status"]) => <RequestStatusTag status={v} /> },
      ]} />
    </Card>
  );
}

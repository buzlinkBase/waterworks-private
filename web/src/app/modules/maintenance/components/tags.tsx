import { Tag, Tooltip } from "antd";
import { formatDateTime } from "@/shared/utils/format";
import { JOB_STATUS_COLOR, JOB_STATUS_LABEL, PRIORITY_COLOR, REQUEST_STATUS_COLOR, REQUEST_STATUS_LABEL } from "../constants/label.const";
import type { JobOrder, JobStatus, Priority, RequestStatus, Timeliness } from "../models/maintenance.model";
import { dueOf } from "../utils/job-rules";

export const PriorityTag = ({ priority }: { priority: Priority }) => <Tag className="m-0" color={PRIORITY_COLOR[priority]}>{priority}</Tag>;
export const JobStatusTag = ({ status }: { status: JobStatus }) => <Tag className="m-0" color={JOB_STATUS_COLOR[status]}>{JOB_STATUS_LABEL[status]}</Tag>;
export const RequestStatusTag = ({ status }: { status: RequestStatus }) => <Tag className="m-0" color={REQUEST_STATUS_COLOR[status]}>{REQUEST_STATUS_LABEL[status]}</Tag>;

const TIMING: Partial<Record<Timeliness, { color: string; word: string }>> = { Late: { color: "red", word: "Late" }, Soon: { color: "orange", word: "Nearly late" } };

/** The time the job must start or finish by, and whether that is late or close. Says nothing once the work is done. */
export function DueTag({ job }: { job: JobOrder }) {
  const due = dueOf(job);
  if (!due) return null;
  const timing = TIMING[due.timing];
  return (
    <Tooltip title={`${due.what} by ${formatDateTime(due.at)}${job.status === "OnHold" ? ". Time on hold may move it." : ""}`}>
      {timing ? <Tag className="m-0" color={timing.color}>{timing.word}</Tag> : <span className="text-gray-500">{due.what} by {formatDateTime(due.at)}</span>}
    </Tooltip>
  );
}

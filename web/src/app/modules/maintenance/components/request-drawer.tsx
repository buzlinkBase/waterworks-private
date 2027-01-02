import { Alert, Descriptions, Drawer, Skeleton } from "antd";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { formatDateTime } from "@/shared/utils/format";
import { SOURCE_LABEL } from "../constants/label.const";
import { JOB_VIEW } from "../constants/permission.const";
import { useServiceRequest } from "../hooks/use-maintenance-queries";
import { JobLink, PlaceLines } from "./job-place";
import { RequestActions } from "./request-actions";
import { JobStatusTag, PriorityTag, RequestStatusTag } from "./tags";

/** One report with all that is known about it. */
export function RequestDrawer({ id, onClose }: { id?: string; onClose: () => void }) {
  const { data: r, isError } = useServiceRequest(id);
  const seesJobs = useHasPermission(JOB_VIEW);
  return (
    <Drawer open={!!id} onClose={onClose} title={r ? `${r.requestNumber} · ${r.problemType}` : "Service request"} size={560} extra={r && <RequestActions request={r} />}>
      {isError ? <Alert type="error" showIcon message="This request could not be loaded." /> : !r ? <Skeleton active /> : (
        <>
          <div className="mb-3 flex gap-2"><RequestStatusTag status={r.status} /><PriorityTag priority={r.priority} /></div>
          <p className="whitespace-pre-wrap">{r.description}</p>
          <Descriptions column={1} size="small">
            <Descriptions.Item label="Where"><div><PlaceLines {...r} /></div></Descriptions.Item>
            <Descriptions.Item label="Reported by">{r.reporterName}{r.reporterContact && ` · ${r.reporterContact}`}</Descriptions.Item>
            <Descriptions.Item label="When">{formatDateTime(r.reportedAt)} · {SOURCE_LABEL[r.source]}</Descriptions.Item>
            <Descriptions.Item label="Taken by">{r.takenBy}</Descriptions.Item>
            <Descriptions.Item label="Seen by the office">{r.acknowledgedAt ? `${r.acknowledgedBy}, ${formatDateTime(r.acknowledgedAt)}` : "Not yet"}</Descriptions.Item>
            {r.jobOrderId && <Descriptions.Item label="Job order"><span className="inline-flex items-center gap-2">{seesJobs ? <JobLink id={r.jobOrderId}>{r.jobNumber}</JobLink> : r.jobNumber}{r.jobStatus && <JobStatusTag status={r.jobStatus} />}</span></Descriptions.Item>}
            {r.duplicateOf && <Descriptions.Item label="Same as">{r.duplicateOf}</Descriptions.Item>}
            {r.resolvedAt && <Descriptions.Item label="Settled">{r.resolvedBy}, {formatDateTime(r.resolvedAt)}</Descriptions.Item>}
            {r.resolution && <Descriptions.Item label="Outcome">{r.resolution}</Descriptions.Item>}
          </Descriptions>
        </>
      )}
    </Drawer>
  );
}

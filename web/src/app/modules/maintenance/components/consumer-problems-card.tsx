import { Card, Table } from "antd";
import { Link } from "@tanstack/react-router";
import type { ActivityJob, ActivityRequest } from "@/app/modules/consumers/models/consumer.model";
import { formatDateTime } from "@/shared/utils/format";
import type { JobStatus, RequestStatus } from "../models/maintenance.model";
import { JobLink } from "./job-place";
import { JobStatusTag, RequestStatusTag } from "./tags";

interface Props { requests: ActivityRequest[] | null; jobs: ActivityJob[] | null }

/** The problems reported at a consumer and the jobs done there. */
export function ConsumerProblemsCard({ requests, jobs }: Props) {
  const rows = [
    ...(requests ?? []).map((r) => ({ key: r.id, at: r.reportedAt, what: r.problemType, detail: r.description, number: <Link to={"/service-requests" as never} search={{ request: r.id } as never}>{r.requestNumber}</Link>, kind: "Reported", status: <RequestStatusTag status={r.status as RequestStatus} /> })),
    ...(jobs ?? []).map((j) => ({ key: j.id, at: j.reportedAt, what: j.problemType, detail: j.description, number: <JobLink id={j.id}>{j.jobNumber}</JobLink>, kind: j.isChargeable ? "Job order, consumer pays" : "Job order", status: <JobStatusTag status={j.status as JobStatus} /> })),
  ].sort((a, b) => b.at.localeCompare(a.at));
  return (
    <Card title="Problems and repairs">
        <Table size="small" dataSource={rows} scroll={{ x: "max-content" }} pagination={{ pageSize: 10, hideOnSinglePage: true }} columns={[
          { title: "No.", dataIndex: "number" },
          { title: "Type", dataIndex: "kind" },
          { title: "Problem", dataIndex: "what", render: (v: string, r) => <>{v}<div className="max-w-96 truncate text-gray-500">{r.detail}</div></> },
          { title: "Reported", dataIndex: "at", render: formatDateTime },
          { title: "Status", dataIndex: "status" },
        ]} />
    </Card>
  );
}

import { Table } from "antd";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDateTime, formatMoney } from "@/shared/utils/format";
import { JOB_KIND_LABEL } from "../constants/label.const";
import type { JobKind, JobOrder, JobStatus } from "../models/maintenance.model";
import { JobLink } from "./job-place";
import { JobStatusTag } from "./tags";

/** A short history of jobs, for the page of the asset they were done on. */
export function JobsTable({ jobs, loading }: { jobs: JobOrder[]; loading: boolean }) {
  const currency = useCurrency();
  return (
    <Table<JobOrder> size="small" rowKey="id" loading={loading} dataSource={jobs} scroll={{ x: "max-content" }} pagination={{ pageSize: 20, hideOnSinglePage: true }} locale={{ emptyText: "No jobs yet." }}
      columns={[
        { title: "No.", dataIndex: "jobNumber", render: (v: string, j) => <JobLink id={j.id}>{v}</JobLink> },
        { title: "Kind", dataIndex: "kind", render: (v: JobKind) => JOB_KIND_LABEL[v] },
        { title: "Problem", key: "p", render: (_, j) => <>{j.problemType}<div className="text-gray-500">{j.description}</div></> },
        { title: "Reported", dataIndex: "reportedAt", render: formatDateTime },
        { title: "Done", dataIndex: "doneAt", render: formatDateTime },
        { title: "Cost", dataIndex: "actualCost", align: "right", render: (v: number) => formatMoney(v, currency) },
        { title: "Status", dataIndex: "status", render: (v: JobStatus) => <JobStatusTag status={v} /> },
      ]} />
  );
}

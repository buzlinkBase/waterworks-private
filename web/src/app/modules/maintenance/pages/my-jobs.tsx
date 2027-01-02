import { useState } from "react";
import { Alert, Card, Empty, Segmented, Spin } from "antd";
import { EnvironmentOutlined, PhoneOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { PageHeader } from "@/shared/components/page-header";
import { formatDate } from "@/shared/utils/format";
import { JobLink } from "../components/job-place";
import { DueTag, JobStatusTag, PriorityTag } from "../components/tags";
import { HOLD_LABEL } from "../constants/label.const";
import { useJobOrders } from "../hooks/use-maintenance-queries";
import type { JobOrder } from "../models/maintenance.model";

type Shown = "today" | "all" | "done";

/** What the signed-in technician, or a crew they are in, has to do. Made for a phone: big targets, call and directions at hand. */
export default function MyJobs() {
  const [shown, setShown] = useState<Shown>("today");
  const { data, isLoading, isError } = useJobOrders({ mine: true, status: shown === "done" ? "Done" : "Open", page: 1, pageSize: 200 });
  const today = dayjs().format("YYYY-MM-DD");
  const mine = (data?.items ?? []).filter((j) => shown === "done" || (j.status !== "Done" && j.status !== "ForApproval"));
  // Work begun, late or without a day belongs to today too.
  const jobs = shown === "today" ? mine.filter((j) => !j.scheduledOn || j.scheduledOn <= today || j.status === "InProgress" || j.priority === "Emergency") : mine;
  return (
    <>
      <PageHeader title="My jobs" subtitle="Jobs given to you or to your crew, the most urgent first." />
      <Segmented<Shown> block className="mb-4 max-w-md" value={shown} onChange={setShown} options={[{ value: "today", label: "Today" }, { value: "all", label: "All" }, { value: "done", label: "To be checked" }]} />
      {isLoading ? <div className="flex h-40 items-center justify-center"><Spin /></div>
        : isError ? <Alert type="error" showIcon message="Your jobs could not be loaded." />
        : jobs.length === 0 ? <Empty description={shown === "today" ? "No jobs for today." : "No jobs here."} />
        : <div className="grid gap-3 md:grid-cols-2 xl:grid-cols-3">{jobs.map((j) => <JobCard key={j.id} job={j} />)}</div>}
    </>
  );
}

function JobCard({ job: j }: { job: JobOrder }) {
  return (
    <Card size="small" title={<JobLink id={j.id}>{j.jobNumber} · {j.problemType}</JobLink>} extra={<PriorityTag priority={j.priority} />}>
      <div className="flex flex-col gap-2">
        <div>{j.description}</div>
        <div className="text-gray-500">{[j.consumerName, j.assetName, j.address, j.zoneName].filter(Boolean).join(" · ")}</div>
        <div className="flex flex-wrap items-center gap-2"><JobStatusTag status={j.status} />{j.holdReason && <span>{HOLD_LABEL[j.holdReason]}</span>}{j.scheduledOn && <span>{formatDate(j.scheduledOn)}</span>}<DueTag job={j} /></div>
        <div className="flex flex-wrap gap-5 text-base">
          <JobLink id={j.id}>Open</JobLink>
          {j.contactNo && <a href={`tel:${j.contactNo.replace(/[^\d+]/g, "")}`}><PhoneOutlined /> {j.contactName ?? "Call"}</a>}
          {j.latitude !== null && j.longitude !== null && <a href={`https://www.google.com/maps/dir/?api=1&destination=${j.latitude},${j.longitude}`} target="_blank" rel="noreferrer"><EnvironmentOutlined /> Directions</a>}
        </div>
      </div>
    </Card>
  );
}

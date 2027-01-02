import { Card } from "antd";
import { formatDate } from "@/shared/utils/format";
import { HOLD_LABEL, JOB_STATUS_LABEL, OPEN_JOB_STATUSES } from "../constants/label.const";
import type { JobOrder } from "../models/maintenance.model";
import { JobLink, whoHas } from "./job-place";
import { DueTag, PriorityTag } from "./tags";

/** The unfinished jobs, a column per status, most urgent first. */
export function JobBoard({ jobs }: { jobs: JobOrder[] }) {
  return (
    <div className="flex gap-3 overflow-x-auto pb-2">
      {OPEN_JOB_STATUSES.map((status) => {
        const column = jobs.filter((j) => j.status === status);
        return (
          <section key={status} aria-label={JOB_STATUS_LABEL[status]} className="flex w-64 shrink-0 flex-col gap-2 xl:w-auto xl:min-w-0 xl:flex-1">
            <div className="flex justify-between font-semibold"><span>{JOB_STATUS_LABEL[status]}</span><span className="text-gray-500">{column.length}</span></div>
            {column.length === 0 && <div className="text-gray-500">None</div>}
            {column.map((j) => (
              <Card key={j.id} size="small">
                <div className="flex flex-wrap items-center justify-between gap-x-2 gap-y-1"><JobLink id={j.id}><strong className="whitespace-nowrap">{j.jobNumber}</strong></JobLink><PriorityTag priority={j.priority} /></div>
                <div className="mt-1 font-medium">{j.problemType}</div>
                <div className="truncate text-gray-500" title={j.address ?? undefined}>{j.consumerName ?? j.assetName ?? j.address ?? "On the map"}</div>
                <div className="truncate">{whoHas(j) || "Nobody yet"}{j.scheduledOn && ` · ${formatDate(j.scheduledOn)}`}</div>
                {j.holdReason && <div className="text-gray-500">{HOLD_LABEL[j.holdReason]}</div>}
                <div className="mt-1 text-xs"><DueTag job={j} /></div>
              </Card>
            ))}
          </section>
        );
      })}
    </div>
  );
}

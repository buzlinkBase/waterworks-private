import { Alert } from "antd";
import { formatDateTime } from "@/shared/utils/format";
import { JOB_STATUS_LABEL, REQUEST_STATUS_LABEL } from "../constants/label.const";
import type { JobStatus, RequestStatus, SimilarProblem } from "../models/maintenance.model";

export const similarStatus = (s: SimilarProblem) => (s.kind === "job" ? JOB_STATUS_LABEL[s.status as JobStatus] : REQUEST_STATUS_LABEL[s.status as RequestStatus]) ?? s.status;

/** Unfinished reports and jobs that may be the same problem, so a caller can be told it is known. */
export function SimilarList({ found, hint }: { found: SimilarProblem[]; hint: string }) {
  if (found.length === 0) return null;
  return (
    <Alert className="mb-4" type="warning" showIcon message={found.length === 1 ? "This may already be reported" : `${found.length} reports or jobs may be about the same problem`}
      description={
        <>
          <ul className="my-1 pl-4">
            {found.map((s) => (
              <li key={s.kind + s.id}>
                <strong>{s.number}</strong> {s.problemType}: {s.description} <span className="text-gray-500">({s.why}, {similarStatus(s)}, {formatDateTime(s.reportedAt)})</span>
              </li>
            ))}
          </ul>
          {hint}
        </>
      } />
  );
}

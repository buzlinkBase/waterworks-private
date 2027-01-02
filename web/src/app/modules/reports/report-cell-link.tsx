import { Link } from "@tanstack/react-router";
import { Button } from "antd";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { BillLink } from "@/app/modules/billing/components/bill-link";
import { cashieringApi } from "@/app/modules/cashiering/services/cashiering.api";
import { JOB_VIEW, MAINTENANCE_VIEW, REQUEST_VIEW } from "@/app/modules/maintenance/constants/permission.const";
import { openFile } from "@/shared/utils/open-file";
import { reportSearch } from "./report-search";

export interface ReportLink { kind: "consumer" | "bill" | "receipt" | "report" | "job" | "request" | "asset"; id: string | null; report: string | null; query: Record<string, unknown> | null }

/** A name or figure of a report that opens what it stands for. Plain text for someone who can't view that. */
export function ReportCellLink({ link, children }: { link: ReportLink; children: React.ReactNode }) {
  const canViewConsumers = useHasPermission("waterworks:Consumer:View");
  const canViewPayments = useHasPermission("waterworks:Cashiering:View");
  const canViewJobs = useHasPermission(JOB_VIEW);
  const canViewRequests = useHasPermission(REQUEST_VIEW);
  const canViewAssets = useHasPermission(MAINTENANCE_VIEW);
  if (link.kind === "report" && link.report) return <Link to="/reports/$key" params={{ key: link.report }} search={reportSearch(link.query ?? {}) as never}>{children}</Link>;
  if (link.kind === "consumer" && link.id && canViewConsumers) return <Link to="/consumers/$id" params={{ id: link.id }}>{children}</Link>;
  if (link.kind === "bill" && link.id) return <BillLink billId={link.id}>{children}</BillLink>;
  if (link.kind === "receipt" && link.id && canViewPayments)
    return <Button type="link" size="small" className="h-auto p-0" onClick={() => void openFile(cashieringApi.receiptUrl(link.id!))}>{children}</Button>;
  if (link.kind === "job" && link.id && canViewJobs) return <Link to="/job-orders/$id" params={{ id: link.id }}>{children}</Link>;
  if (link.kind === "request" && link.id && canViewRequests) return <Link to="/service-requests" search={{ request: link.id } as never}>{children}</Link>;
  if (link.kind === "asset" && link.id && canViewAssets) return <Link to="/maintenance/assets/$id" params={{ id: link.id }}>{children}</Link>;
  return <>{children}</>;
}

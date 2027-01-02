import { Card } from "antd";
import { Link } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { JOB_VIEW, MAINTENANCE_VIEW, REQUEST_VIEW } from "../constants/permission.const";
import { useMaintenanceCounts } from "../hooks/use-maintenance-queries";

/** What waits on the field work right now. Each figure opens the jobs it counts. */
export function RepairsCard() {
  const may = useHasPermission(JOB_VIEW);
  const mayRequests = useHasPermission(REQUEST_VIEW);
  const mayMaintenance = useHasPermission(MAINTENANCE_VIEW);
  const { data: c } = useMaintenanceCounts(may);
  if (!may || !c) return null;
  const tiles: { label: string; n: number; to: string; search?: Record<string, unknown>; warn?: boolean; shown?: boolean }[] = [
    { label: "New requests", n: c.newRequests, to: "/service-requests", shown: mayRequests },
    { label: "Open jobs", n: c.open, to: "/job-orders" },
    { label: "Late", n: c.late, to: "/job-orders", search: { late: true }, warn: true },
    { label: "Emergencies", n: c.emergencies, to: "/job-orders", search: { priority: "Emergency" }, warn: true },
    { label: "Nobody assigned", n: c.unassigned, to: "/job-orders", search: { unassigned: true } },
    { label: "On hold", n: c.onHold, to: "/job-orders", search: { status: "OnHold" } },
    { label: "For approval", n: c.forApproval, to: "/job-orders", search: { status: "ForApproval" } },
    { label: "To be checked", n: c.toVerify, to: "/job-orders", search: { status: "Done" } },
    { label: "Water interruptions", n: c.interruptions, to: "/maintenance/interruptions", shown: mayMaintenance },
  ];
  return (
    <Card title="Repairs and maintenance" extra={<Link to={"/job-orders" as never}>All jobs</Link>}>
      <div className="grid grid-cols-2 gap-4 sm:grid-cols-3 lg:grid-cols-5 xl:grid-cols-9">
        {tiles.filter((t) => t.shown !== false).map((t) => (
          <Link key={t.label} to={t.to as never} search={(t.search ?? {}) as never} className="text-inherit!">
            <div className={`text-2xl tabular-nums ${t.warn && t.n > 0 ? "text-(--ant-color-error)" : ""}`}>{t.n}</div>
            <div className="text-gray-500">{t.label}</div>
          </Link>
        ))}
      </div>
    </Card>
  );
}

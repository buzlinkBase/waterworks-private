import { useState } from "react";
import { Alert, Card, Input, Select } from "antd";
import { useNavigate, useSearch } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { formatDateTime } from "@/shared/utils/format";
import { JobLink, PlaceLines } from "../components/job-place";
import { ReportProblemModal } from "../components/report-problem-modal";
import { RequestActions } from "../components/request-actions";
import { RequestDrawer } from "../components/request-drawer";
import { PriorityTag, RequestStatusTag } from "../components/tags";
import { choices, PRIORITIES, REQUEST_STATUS_LABEL, SOURCE_LABEL } from "../constants/label.const";
import { JOB_VIEW, REQUEST_CREATE } from "../constants/permission.const";
import { useProblemTypeChoices, useZoneChoices } from "../hooks/use-choices";
import { useServiceRequests } from "../hooks/use-maintenance-queries";
import type { Priority, ServiceRequest, ServiceRequestQuery } from "../models/maintenance.model";

/** Problems people reported. Each one waits here until someone decides what is done about it. */
export default function ServiceRequests() {
  const navigate = useNavigate();
  // A link to one report opens it beside the list.
  const { request } = useSearch({ strict: false }) as { request?: string };
  const open = (id?: string) => void navigate({ to: "/service-requests", search: id ? { request: id } : {}, replace: !id } as never);
  const [reporting, setReporting] = useState(false);
  const [query, setQuery] = useState<ServiceRequestQuery>({ status: "Open", page: 1, pageSize: 25 });
  const change = (part: Partial<ServiceRequestQuery>) => setQuery((q) => ({ ...q, ...part, page: 1 }));
  const { data, isLoading, isError, isFetching } = useServiceRequests(query);
  const types = useProblemTypeChoices(query.problemTypeId);
  const zones = useZoneChoices();
  const seesJobs = useHasPermission(JOB_VIEW);
  return (
    <>
      <PageHeader title="Service requests" subtitle="Leaks, no water, faulty meters and other problems people report, until they are settled."
        actions={<PermissionGate permission={REQUEST_CREATE}><Button type="primary" onClick={() => setReporting(true)}>Report a problem</Button></PermissionGate>} />
      <Card>
        <div className="mb-4 flex flex-wrap gap-2">
          <Input.Search allowClear className="w-72!" placeholder="Number, name, consumer or address" onSearch={(v) => change({ search: v.trim() || undefined })} />
          <Select className="w-44" value={query.status ?? "All"} onChange={(v) => change({ status: v === "All" ? undefined : v })}
            options={[{ value: "Open", label: "Not settled" }, { value: "Waiting", label: "New, no decision yet" }, { value: "All", label: "Any status" }, ...choices(REQUEST_STATUS_LABEL).filter((o) => o.value !== "Open")]} />
          <Select allowClear className="w-36" placeholder="Priority" value={query.priority} onChange={(priority?: Priority) => change({ priority })} options={PRIORITIES.map((p) => ({ value: p, label: p }))} />
          <Select allowClear showSearch optionFilterProp="label" className="w-48" placeholder="Problem" value={query.problemTypeId} onChange={(problemTypeId?: string) => change({ problemTypeId })} options={types} />
          {zones.allowed && <Select allowClear showSearch optionFilterProp="label" className="w-48" placeholder="Zone" value={query.zoneId} onChange={(zoneId?: string) => change({ zoneId })} options={zones.options} />}
        </div>
        {isError && <Alert className="mb-4" type="error" showIcon message="The service requests could not be loaded." />}
        <FitTable<ServiceRequest> rowKey="id" loading={isLoading || isFetching} dataSource={data?.items ?? []} locale={{ emptyText: "No service requests match." }}
          pagination={{ current: query.page, pageSize: query.pageSize, total: data?.total ?? 0, onChange: (page) => setQuery((q) => ({ ...q, page })), showSizeChanger: false, showTotal: (n) => `${n.toLocaleString()} request${n === 1 ? "" : "s"}` }}
          columns={[
            { title: "No.", dataIndex: "requestNumber", render: (v: string, r) => <Button type="link" size="small" className="h-auto p-0" onClick={() => open(r.id)}>{v}</Button> },
            { title: "Problem", key: "p", render: (_, r) => <><div>{r.problemType}</div><div className="max-w-72 truncate text-gray-500" title={r.description}>{r.description}</div></> },
            { title: "Priority", dataIndex: "priority", render: (v: Priority) => <PriorityTag priority={v} /> },
            { title: "Where", key: "w", render: (_, r) => <PlaceLines {...r} /> },
            { title: "Reported by", dataIndex: "reporterName", render: (v: string, r) => <><div>{v}</div><div className="text-gray-500">{r.reporterContact ?? SOURCE_LABEL[r.source]}</div></> },
            { title: "Reported", dataIndex: "reportedAt", render: formatDateTime },
            { title: "Status", dataIndex: "status", render: (v: ServiceRequest["status"], r) => <><RequestStatusTag status={v} />{v === "Open" && r.acknowledgedAt && <div className="text-gray-500">Seen</div>}</> },
            { title: "Job order", key: "j", render: (_, r) => (r.jobOrderId ? (seesJobs ? <JobLink id={r.jobOrderId}>{r.jobNumber}</JobLink> : r.jobNumber) : "—") },
            { title: "", key: "x", render: (_, r) => <RequestActions request={r} /> },
          ]} />
      </Card>
      <ReportProblemModal open={reporting} onClose={() => setReporting(false)} />
      <RequestDrawer id={request} onClose={() => open()} />
    </>
  );
}

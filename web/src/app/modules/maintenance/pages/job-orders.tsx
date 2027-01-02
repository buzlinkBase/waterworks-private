import { lazy, Suspense, useEffect, useState } from "react";
import { Alert, Card, Checkbox, DatePicker, Input, Segmented, Select, Spin } from "antd";
import { AppstoreOutlined, EnvironmentOutlined, UnorderedListOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { useNavigate, useSearch } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatDateTime, formatMoney } from "@/shared/utils/format";
import { DaySheetButton } from "../components/day-sheet-button";
import { JobBoard } from "../components/job-board";
import { JobFormModal } from "../components/job-form-modal";
import { JobLink, PlaceLines, whoHas } from "../components/job-place";
import { DueTag, JobStatusTag, PriorityTag } from "../components/tags";
import { choices, HOLD_LABEL, JOB_KIND_LABEL, JOB_STATUS_LABEL, PRIORITIES } from "../constants/label.const";
import { JOB_CREATE } from "../constants/permission.const";
import { useCrewChoices, useProblemTypeChoices, useZoneChoices } from "../hooks/use-choices";
import { useJobOrders } from "../hooks/use-maintenance-queries";
import type { JobOrder } from "../models/maintenance.model";
import { readJobSearch, toJobQuery, writeJobSearch, type JobSearch, type JobView } from "../utils/job-search";

// Loaded when opened: it brings the map library.
const JobMap = lazy(() => import("../components/job-map"));

/** Every job order: as a list, a board by status, or on the map. What is chosen is in the address, so Back returns to it. */
export default function JobOrders() {
  const navigate = useNavigate();
  const search = readJobSearch(useSearch({ strict: false }) as Record<string, unknown>);
  const [page, setPage] = useState(1);
  const [making, setMaking] = useState(false);
  const address = JSON.stringify(search);
  useEffect(() => setPage(1), [address]);
  const change = (part: Partial<JobSearch>) => void navigate({ to: "/job-orders", search: writeJobSearch({ ...search, ...part }), replace: true } as never);
  const { data, isLoading, isError, isFetching } = useJobOrders(toJobQuery(search, page));
  const types = useProblemTypeChoices(search.problemTypeId);
  const crews = useCrewChoices(search.crewId);
  const zones = useZoneChoices();
  const currency = useCurrency();
  const jobs = data?.items ?? [];
  const isList = search.view === "list";

  return (
    <>
      <PageHeader title="Job orders" subtitle="Repairs, inspections and scheduled care, from the plan to the checked work."
        actions={<><DaySheetButton /><PermissionGate permission={JOB_CREATE}><Button type="primary" onClick={() => setMaking(true)}>New job order</Button></PermissionGate></>} />
      <Card>
        <div className="mb-4 flex flex-wrap items-center gap-2">
          <Segmented<JobView> value={search.view} onChange={(view) => change({ view })} options={[{ value: "list", label: "List", icon: <UnorderedListOutlined /> }, { value: "board", label: "Board", icon: <AppstoreOutlined /> }, { value: "map", label: "Map", icon: <EnvironmentOutlined /> }]} />
          <Input.Search key={search.search ?? ""} allowClear className="w-72!" placeholder="Number, consumer, asset or address" defaultValue={search.search} onSearch={(v) => change({ search: v.trim() || undefined })} />
          {isList && <Select className="w-40" value={search.status} onChange={(status) => change({ status })} options={[{ value: "Open", label: "Not finished" }, { value: "All", label: "Any status" }, ...choices(JOB_STATUS_LABEL)]} />}
          <Select allowClear className="w-36" placeholder="Priority" value={search.priority} onChange={(priority) => change({ priority })} options={PRIORITIES.map((p) => ({ value: p, label: p }))} />
          <Select allowClear className="w-36" placeholder="Kind" value={search.kind} onChange={(kind) => change({ kind })} options={choices(JOB_KIND_LABEL)} />
          <Select allowClear showSearch optionFilterProp="label" className="w-44" placeholder="Problem" value={search.problemTypeId} onChange={(problemTypeId) => change({ problemTypeId })} options={types} />
          <Select allowClear showSearch optionFilterProp="label" className="w-40" placeholder="Crew" value={search.crewId} onChange={(crewId) => change({ crewId })} options={crews} />
          {zones.allowed && <Select allowClear showSearch optionFilterProp="label" className="w-44" placeholder="Zone" value={search.zoneId} onChange={(zoneId) => change({ zoneId })} options={zones.options} />}
          <DatePicker placeholder="Scheduled on" format="MMM D, YYYY" value={search.scheduledOn ? dayjs(search.scheduledOn) : null} onChange={(d) => change({ scheduledOn: d?.format("YYYY-MM-DD") })} />
          <Checkbox checked={!!search.late} onChange={(e) => change({ late: e.target.checked || undefined })}>Late</Checkbox>
          <Checkbox checked={!!search.unassigned} onChange={(e) => change({ unassigned: e.target.checked || undefined })}>Nobody assigned</Checkbox>
        </div>
        {isError && <Alert className="mb-4" type="error" showIcon message="The job orders could not be loaded." />}
        {!isList && data && data.total > jobs.length && <Alert className="mb-4" type="info" showIcon message={`The ${jobs.length} most urgent of ${data.total} open jobs are shown. Narrow them with the filters to see the others.`} />}
        {search.view === "board" && (isLoading ? <div className="flex h-40 items-center justify-center"><Spin /></div> : <JobBoard jobs={jobs} />)}
        {search.view === "map" && <Suspense fallback={<div className="flex h-40 items-center justify-center"><Spin /></div>}><JobMap jobs={jobs} /></Suspense>}
        {isList && (
          <FitTable<JobOrder> rowKey="id" loading={isLoading || isFetching} dataSource={jobs} locale={{ emptyText: "No job orders match." }}
            pagination={{ current: page, pageSize: 25, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false, showTotal: (n) => `${n.toLocaleString()} job${n === 1 ? "" : "s"}` }}
            columns={[
              { title: "No.", dataIndex: "jobNumber", render: (v: string, j) => <JobLink id={j.id}>{v}</JobLink> },
              { title: "Problem", key: "p", render: (_, j) => <><div>{j.problemType}</div><div className="max-w-72 truncate text-gray-500" title={j.description}>{j.description}</div></> },
              { title: "Priority", dataIndex: "priority", render: (v: JobOrder["priority"]) => <PriorityTag priority={v} /> },
              { title: "Where", key: "w", render: (_, j) => <PlaceLines {...j} /> },
              { title: "Status", dataIndex: "status", render: (_, j) => <><JobStatusTag status={j.status} />{j.holdReason && <div className="text-gray-500">{HOLD_LABEL[j.holdReason]}</div>}</> },
              { title: "With", key: "a", render: (_, j) => <><div>{whoHas(j) || "Nobody yet"}</div>{j.scheduledOn && <div className="text-gray-500">{formatDate(j.scheduledOn)}</div>}</> },
              { title: "Reported", dataIndex: "reportedAt", render: formatDateTime },
              { title: "Due", key: "d", render: (_, j) => (j.doneAt ? <>Done {formatDateTime(j.doneAt)}{j.repair === "Late" && <div className="text-gray-500">Late</div>}</> : <DueTag job={j} />) },
              { title: "Cost", key: "c", align: "right", render: (_, j) => (j.actualCost > 0 ? formatMoney(j.actualCost, currency) : j.estimatedCost > 0 ? <span className="text-gray-500">est. {formatMoney(j.estimatedCost, currency)}</span> : "—") },
            ]} />
        )}
      </Card>
      <JobFormModal open={making} onClose={() => setMaking(false)} onSaved={(d) => void navigate({ to: "/job-orders/$id", params: { id: d.job.id } } as never)} />
    </>
  );
}

import { useState } from "react";
import { Alert, Card, Tag, notification } from "antd";
import { EditOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ActiveTag } from "@/shared/components/active-tag";
import { PageHeader } from "@/shared/components/page-header";
import { formatDate } from "@/shared/utils/format";
import { JobLink } from "../components/job-place";
import { PlanFormModal } from "../components/plan-form-modal";
import { MAINTENANCE_MANAGE } from "../constants/permission.const";
import { usePlans, useRunPlans } from "../hooks/use-maintenance-queries";
import type { Plan } from "../models/maintenance.model";

/** "Every month", "Every 2 weeks". */
export const howOften = ({ every, unit }: Pick<Plan, "every" | "unit">) => { const word = unit.toLowerCase(); return every === 1 ? `Every ${word.slice(0, -1)}` : `Every ${every} ${word}`; };

/** Preventive maintenance: what comes back, when, and the job it has out now. */
export default function Schedules() {
  const { data, isLoading, isError } = usePlans();
  const run = useRunPlans();
  const [editing, setEditing] = useState<Plan | "new" | null>(null);
  const today = dayjs().format("YYYY-MM-DD");
  const runNow = async () => {
    const made = await run.mutateAsync();
    notification.success({ message: made === 0 ? "Nothing is due yet." : `${made} job order${made === 1 ? "" : "s"} made.` });
  };
  return (
    <>
      <PageHeader title="Schedules" subtitle="Care that comes back, such as flushing lines and servicing pumps. A job order is made each time it is due."
        actions={<PermissionGate permission={MAINTENANCE_MANAGE}><Button loading={run.isPending} onClick={() => void runNow()}>Make the due jobs now</Button><Button type="primary" onClick={() => setEditing("new")}>Add a schedule</Button></PermissionGate>} />
      <Card>
        {isError && <Alert className="mb-4" type="error" showIcon message="The schedules could not be loaded." />}
        <FitTable<Plan> rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 50, hideOnSinglePage: true, showSizeChanger: false }} locale={{ emptyText: "No schedules yet." }}
          columns={[
            { title: "Name", dataIndex: "name", render: (v: string, p) => <>{v}<div className="text-gray-500">{p.problemType}</div></> },
            { title: "For", key: "f", render: (_, p) => [p.assetName, p.zoneName].filter(Boolean).join(" · ") },
            { title: "How often", key: "h", render: (_, p) => <>{howOften(p)}<div className="text-gray-500">{p.fromCompletion ? "from the day it was done" : "from the day it was due"}</div></> },
            { title: "Next due", dataIndex: "nextDueOn", sorter: (a, b) => a.nextDueOn.localeCompare(b.nextDueOn), render: (v: string, p) => <>{formatDate(v)}{p.isActive && v < today && <Tag className="ml-2" color="red">Overdue</Tag>}</> },
            { title: "Job out now", key: "j", render: (_, p) => (p.openJobId ? <><JobLink id={p.openJobId}>{p.openJobNumber}</JobLink><div className="text-gray-500">due {formatDate(p.openJobDueOn)}{p.openJobDueOn && p.openJobDueOn < today && <Tag className="ml-2" color="red">Late</Tag>}</div></> : "—") },
            { title: "Last done", dataIndex: "lastDoneAt", render: formatDate },
            { title: "Crew", dataIndex: "crewName", render: (v: string | null) => v ?? "—" },
            { title: "Status", dataIndex: "isActive", render: (v: boolean) => <ActiveTag active={v} /> },
            { title: "", key: "x", render: (_, p) => <PermissionGate permission={MAINTENANCE_MANAGE}><IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(p)} /></PermissionGate> },
          ]} />
      </Card>
      <PlanFormModal open={editing !== null} editing={editing === "new" ? null : editing} onClose={() => setEditing(null)} />
    </>
  );
}

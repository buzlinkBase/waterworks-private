import { useState } from "react";
import { Alert, Card, DatePicker, Form, Input, Modal, Select, Tag } from "antd";
import { CheckCircleOutlined, CloseCircleOutlined, EditOutlined, PrinterOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { RowActions } from "@/shared/components/row-actions";
import { formatDateTime } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { InterruptionModal } from "../components/interruption-modal";
import { JobLink } from "../components/job-place";
import { ReasonModal } from "../components/reason-modal";
import { INTERRUPTION_COLOR } from "../constants/label.const";
import { JOB_VIEW, MAINTENANCE_MANAGE } from "../constants/permission.const";
import { useCancelInterruption, useInterruptions, useRestoreWater } from "../hooks/use-maintenance-queries";
import type { Interruption, InterruptionStatus } from "../models/maintenance.model";
import { maintenanceApi } from "../services/maintenance.api";

/** When and where the water goes off: planned and in an emergency, with the notice to post. */
export default function Interruptions() {
  const [status, setStatus] = useState<string>();
  const [page, setPage] = useState(1);
  const [editing, setEditing] = useState<Interruption | "new" | null>(null);
  const [restoring, setRestoring] = useState<Interruption | null>(null);
  const [cancelling, setCancelling] = useState<Interruption | null>(null);
  const cancel = useCancelInterruption();
  const seesJobs = useHasPermission(JOB_VIEW);
  const { data, isLoading, isError } = useInterruptions({ status, page, pageSize: 25 });
  return (
    <>
      <PageHeader title="Water interruptions" subtitle="When and where the water goes off, and when it came back."
        actions={<PermissionGate permission={MAINTENANCE_MANAGE}><Button type="primary" onClick={() => setEditing("new")}>Announce an interruption</Button></PermissionGate>} />
      <Card>
        <div className="mb-4"><Select allowClear className="w-44" placeholder="Any status" value={status} onChange={(v) => { setStatus(v); setPage(1); }} options={[{ value: "Open", label: "Coming or ongoing" }, ...(Object.keys(INTERRUPTION_COLOR) as InterruptionStatus[]).map((s) => ({ value: s, label: s }))]} /></div>
        {isError && <Alert className="mb-4" type="error" showIcon message="The interruptions could not be loaded." />}
        <FitTable<Interruption> rowKey="id" loading={isLoading} dataSource={data?.items ?? []} locale={{ emptyText: "No water interruptions." }}
          pagination={{ current: page, pageSize: 25, total: data?.total ?? 0, onChange: setPage, showSizeChanger: false, hideOnSinglePage: true }}
          columns={[
            { title: "No.", dataIndex: "interruptionNumber", render: (v: string, i) => <>{v}{i.jobOrderId && <div>{seesJobs ? <JobLink id={i.jobOrderId}>{i.jobNumber}</JobLink> : i.jobNumber}</div>}</> },
            { title: "Reason", dataIndex: "reason", render: (v: string, i) => <>{v}<div className="text-gray-500">{i.kind}</div></> },
            { title: "Zones", key: "z", render: (_, i) => <>{i.zones.map((z) => z.name).join(", ")}{i.areas && <div className="max-w-64 truncate text-gray-500" title={i.areas}>{i.areas}</div>}</> },
            { title: "Water off", dataIndex: "startsAt", render: formatDateTime },
            { title: "Back", key: "b", render: (_, i) => (i.restoredAt ? formatDateTime(i.restoredAt) : i.status === "Cancelled" ? "—" : <span className="text-gray-500">expected {formatDateTime(i.expectedEndAt)}</span>) },
            { title: "Hours", dataIndex: "hours", align: "right", render: (v: number | null) => v ?? "—" },
            { title: "Consumers", dataIndex: "consumersAffected", align: "right", render: (v: number, i) => <>{v.toLocaleString()}{i.emailConsumers && <div className="text-gray-500">{i.isEmailing ? `Emailing, ${i.emailed.toLocaleString()} so far` : `${i.emailed.toLocaleString()} emailed`}</div>}</> },
            { title: "Status", dataIndex: "status", render: (v: InterruptionStatus, i) => <><Tag color={INTERRUPTION_COLOR[v]}>{v}</Tag>{i.isLate && <Tag color="red">Over time</Tag>}</> },
            {
              title: "", key: "x", render: (_, i) => (
                <RowActions>
                  {i.status !== "Cancelled" && <IconAction title="Print the notice" icon={<PrinterOutlined />} onClick={() => void openFile(maintenanceApi.noticeUrl(i.id))} />}
                  {(i.status === "Scheduled" || i.status === "Ongoing") && (
                    <PermissionGate permission={MAINTENANCE_MANAGE}>
                      {i.status === "Ongoing" && <IconAction title="The water is back" icon={<CheckCircleOutlined />} write onClick={() => setRestoring(i)} />}
                      <IconAction title="Change" icon={<EditOutlined />} write onClick={() => setEditing(i)} />
                      <IconAction title="Cancel it" icon={<CloseCircleOutlined />} danger write onClick={() => setCancelling(i)} />
                    </PermissionGate>
                  )}
                </RowActions>
              ),
            },
          ]} />
      </Card>
      <InterruptionModal open={editing !== null} editing={editing === "new" ? null : editing} onClose={() => setEditing(null)} />
      <RestoreModal interruption={restoring} onClose={() => setRestoring(null)} />
      <ReasonModal open={cancelling !== null} title={`Cancel ${cancelling?.interruptionNumber ?? ""}`} okText="Cancel it" loading={cancel.isPending} onClose={() => setCancelling(null)} onSave={(reason) => cancel.mutateAsync({ id: cancelling!.id, reason })}>
        For one that did not happen. If the water did go off, record when it came back instead.{cancelling?.emailConsumers && " Consumers who were emailed are told it is cancelled."}
      </ReasonModal>
    </>
  );
}

function RestoreModal({ interruption, onClose }: { interruption: Interruption | null; onClose: () => void }) {
  const restore = useRestoreWater();
  const [at, setAt] = useState<dayjs.Dayjs | null>(null);
  const [note, setNote] = useState("");
  return (
    <Modal open={interruption !== null} title={`Water is back: ${interruption?.interruptionNumber ?? ""}`} okText="Save" onCancel={onClose} afterClose={() => { setAt(null); setNote(""); }} okButtonProps={{ loading: restore.isPending }}
      onOk={async () => { await restore.mutateAsync({ id: interruption!.id, body: { at: at?.toISOString() ?? null, note: note.trim() || null } }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Back at" extra={interruption?.emailConsumers ? "Now if empty. Consumers who were emailed are told the water is back." : "Now if empty."}><DatePicker className="w-full" showTime={{ format: "HH:mm" }} format="MMM D, YYYY h:mm A" value={at} onChange={setAt} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
        <Form.Item label="Note"><Input maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} /></Form.Item>
      </Form>
    </Modal>
  );
}

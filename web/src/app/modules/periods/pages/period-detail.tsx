import { useState } from "react";
import { Alert, Card, Input, Modal, Spin, Tag } from "antd";
import { CalendarOutlined, CopyOutlined, EditOutlined, LockOutlined, UnlockOutlined } from "@ant-design/icons";
import { useParams } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PageHeader } from "@/shared/components/page-header";
import { formatDate } from "@/shared/utils/format";
import { ScheduleModal } from "../components/schedule-modal";
import { LockMonthModal } from "../components/lock-month-modal";
import { useCopyForward, usePeriod, useUnlockPeriod } from "../hooks/use-period-queries";
import type { CopyForwardResult, ZoneScheduleRow } from "../models/period.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

export default function PeriodDetail() {
  const { id } = useParams({ strict: false }) as { id: string };
  const { data: period, isLoading, isError } = usePeriod(id);
  const copy = useCopyForward(id);
  const unlock = useUnlockPeriod(id);
  const [locking, setLocking] = useState(false);
  const [editing, setEditing] = useState<ZoneScheduleRow | null>(null);
  const [copied, setCopied] = useState<CopyForwardResult | null>(null);
  const [reopening, setReopening] = useState(false);
  const [reason, setReason] = useState("");

  if (isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  if (isError || !period) return <Alert type="error" showIcon message="This billing period could not be loaded." />;

  const unscheduled = period.zones.filter((z) => !z.schedule).length;

  return (
    <>
      <PageHeader
        title={period.name}
        subtitle={<>{period.isLocked ? <Tag icon={<LockOutlined />}>Locked</Tag> : <Tag color="blue">Open</Tag>} {period.zones.length - unscheduled} of {period.zones.length} zones scheduled</>}
        actions={
          <>
            {!period.isLocked && unscheduled > 0 && (
              <PermissionGate permission="waterworks:Billing Schedule:Edit">
                <Button icon={<CopyOutlined />} loading={copy.isPending} onClick={async () => setCopied(await copy.mutateAsync())}>Copy from the previous period</Button>
              </PermissionGate>
            )}
            <PermissionGate permission="waterworks:Billing Schedule:Lock">
              <Button icon={period.isLocked ? <UnlockOutlined /> : <LockOutlined />} onClick={() => (period.isLocked ? setReopening(true) : setLocking(true))}>
                {period.isLocked ? "Reopen" : "Lock the month"}
              </Button>
            </PermissionGate>
          </>
        }
      />
      {period.isLocked && (
        <Alert className="mb-4" type="info" showIcon message="This month is locked: its schedule, readings and bills can't be changed, no more bills can be posted, and payments can't be dated into it. Corrections go through adjustments, or reopen the month with a reason."
          description={`Locked ${period.lockedAt ? new Date(period.lockedAt).toLocaleString() : ""} by ${period.lockedBy ?? "someone"}.${period.unlockReason ? ` Last reopened by ${period.unlockedBy}: ${period.unlockReason}` : ""}`} />
      )}
      {period.isLocked && period.unbilledCount > 0 && (
        <Alert className="mb-4" type="warning" showIcon
          message={`Locked while ${period.unbilledCount} consumer${period.unbilledCount === 1 ? "" : "s"} had no bill. ${period.carryUnbilled ? "Water already read goes on their next bill." : "Water already read is not charged."}`}
          description={`Reason: ${period.unbilledReason}`} />
      )}
      {!period.isLocked && period.draftBills > 0 && <Alert className="mb-4" type="warning" showIcon message={`${period.draftBills} draft bill${period.draftBills === 1 ? "" : "s"} not posted yet. The month can be locked once every bill is posted.`} />}
      <LockMonthModal period={period} open={locking} onClose={() => setLocking(false)} />
      <Modal open={reopening} title={`Reopen ${period.name}`} okText="Reopen" onCancel={() => setReopening(false)} afterClose={() => setReason("")}
        okButtonProps={{ disabled: !reason.trim(), loading: unlock.isPending }}
        onOk={async () => { await unlock.mutateAsync(reason.trim()); setReopening(false); }}>
        <p className="mt-0 text-gray-500">The reason is kept with the month, with your name and the time.</p>
        <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Why does it need to be reopened?" value={reason} onChange={(e) => setReason(e.target.value)} />
      </Modal>
      {copied && (
        <Alert className="mb-4" type={copied.needDates.length ? "warning" : "success"} showIcon closable onClose={() => setCopied(null)}
          message={`${copied.created} zone${copied.created === 1 ? "" : "s"} scheduled from the previous period.`}
          description={copied.needDates.length ? `No earlier schedule to copy for: ${copied.needDates.join(", ")}. Set their dates by hand.` : undefined} />
      )}
      <Card>
        <FitTable<ZoneScheduleRow>
          rowKey="zoneId" dataSource={period.zones} pagination={false}
          locale={{ emptyText: "No zones yet. Add zones under Structure first." }}
          columns={[
            { title: "Barangay", dataIndex: "barangayName" },
            { title: "Zone", dataIndex: "zoneName" },
            { title: "Reader", key: "reader", render: (_, r) => r.schedule?.readerName ?? "—" },
            { title: "Reading", key: "reading", render: (_, r) => (r.schedule ? `${formatDate(r.schedule.readingFrom)} – ${formatDate(r.schedule.readingTo)}` : <Tag>Not scheduled</Tag>) },
            { title: "Bill date", key: "bill", render: (_, r) => (r.schedule ? formatDate(r.schedule.billDate) : "—") },
            { title: "Due", key: "due", render: (_, r) => (r.schedule ? formatDate(r.schedule.dueDate) : "—") },
            { title: "Penalty", key: "penalty", render: (_, r) => (r.schedule ? formatDate(r.schedule.penaltyDate) : "—") },
            { title: "Disconnection", key: "cut", render: (_, r) => (r.schedule ? formatDate(r.schedule.disconnectionDate) : "—") },
            {
              title: "", key: "edit", width: 56,
              render: (_, r) => !period.isLocked && (
                <PermissionGate permission="waterworks:Billing Schedule:Edit">
                  <IconAction title={r.schedule ? "Edit" : "Set dates"} icon={r.schedule ? <EditOutlined /> : <CalendarOutlined />} write onClick={() => setEditing(r)} />
                </PermissionGate>
              ),
            },
          ]}
        />
      </Card>
      <ScheduleModal periodId={period.id} periodName={period.name} zone={editing} onClose={() => setEditing(null)} />
    </>
  );
}

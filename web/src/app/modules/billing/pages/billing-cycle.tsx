import { useEffect, useState } from "react";
import { Alert, Card, Progress, Select, Table, Tag, Tooltip, Typography } from "antd";
import { Link, useNavigate } from "@tanstack/react-router";
import { EditOutlined, EyeOutlined, FileAddOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { formatDate } from "@/shared/utils/format";
import { usePeriods } from "@/app/modules/periods/hooks/use-period-queries";
import { useBoard, useGenerate } from "../hooks/use-billing-queries";
import type { BoardZoneRow } from "../models/billing.model";

const pct = (part: number, whole: number) => (whole === 0 ? 0 : Math.round((part / whole) * 100));

/** Where every zone stands this month: schedule, readings, review, bills. The billing officer's starting point. */
export default function BillingCycle() {
  const navigate = useNavigate();
  const { data: periods } = usePeriods();
  const [periodId, setPeriodId] = useState<string | undefined>();
  const { data: board, isLoading } = useBoard(periodId);
  const generate = useGenerate();

  useEffect(() => {
    if (!periodId && periods?.length) setPeriodId((periods.find((p) => !p.isLocked) ?? periods[0]).id);
  }, [periods, periodId]);

  const makeBills = async (scope: "Zone" | "Location", zoneId?: string) => {
    if (!periodId) return;
    const run = await generate.mutateAsync({ billingPeriodId: periodId, scope, scopeId: scope === "Zone" ? zoneId! : null });
    await navigate({ to: "/billing/runs/$id", params: { id: run.id } });
  };

  const totals = (board ?? []).reduce(
    (t, z) => ({ withMeter: t.withMeter + z.withMeter, approved: t.approved + z.approved, drafts: t.drafts + z.drafts, posted: t.posted + z.posted + z.released }),
    { withMeter: 0, approved: 0, drafts: 0, posted: 0 },
  );

  return (
    <>
      <PageHeader
        title="Billing cycle"
        subtitle="Each zone's month at a glance: is it scheduled, read, reviewed and billed. Start the bills for a zone when its readings are approved."
        actions={
          <PermissionGate permission="waterworks:Bill Run:Run">
            <Button type="primary" loading={generate.isPending} disabled={!periodId} onClick={() => void makeBills("Location")}>Make bills for all zones</Button>
          </PermissionGate>
        }
      />
      <Card className="mb-4">
        <div className="flex flex-wrap items-center gap-4">
          <Select
            className="w-56" placeholder="Billing period" value={periodId} onChange={setPeriodId}
            options={(periods ?? []).map((p) => ({ value: p.id, label: `${p.name}${p.isLocked ? " (locked)" : ""}` }))}
          />
          {board && (
            <Typography.Text type="secondary">
              {totals.approved} of {totals.withMeter} readings approved · {totals.drafts} draft bills · {totals.posted} posted
            </Typography.Text>
          )}
        </div>
      </Card>

      {periods && periods.length === 0 ? (
        <Alert type="info" showIcon message="There is no billing period yet." description={<Link to="/periods">Add the month under Billing periods.</Link>} />
      ) : (
        <Card>
          <Table<BoardZoneRow>
            rowKey="zoneId" loading={isLoading} dataSource={board ?? []} pagination={false} scroll={{ x: "max-content" }}
            locale={{ emptyText: "No zones yet. Add them under Structure." }}
            columns={[
              {
                title: "Zone", key: "zone",
                render: (_, z) => (<div><div>{z.zoneName}</div><Typography.Text type="secondary" className="text-xs">{z.barangayName}</Typography.Text></div>),
              },
              {
                title: "Schedule", key: "schedule",
                render: (_, z) => z.hasSchedule
                  ? <span>{formatDate(z.readingFrom)} – {formatDate(z.readingTo)}<br /><Typography.Text type="secondary" className="text-xs">Bill date {formatDate(z.billDate)}</Typography.Text></span>
                  : <Link to="/periods/$id" params={{ id: periodId ?? "" }}><Tag color="orange">Not scheduled</Tag></Link>,
              },
              {
                title: "Read", key: "read", width: 190,
                render: (_, z) => (
                  <Tooltip title={`${z.read} of ${z.withMeter} meters read`}>
                    <Progress percent={pct(z.read, z.withMeter)} size="small" format={() => `${z.read}/${z.withMeter}`} />
                  </Tooltip>
                ),
              },
              {
                title: "Approved", key: "approved", width: 190,
                render: (_, z) => (
                  <Tooltip title={`${z.approved} of ${z.withMeter} approved`}>
                    <Progress percent={pct(z.approved, z.withMeter)} size="small" status={z.approved === z.withMeter && z.withMeter > 0 ? "success" : "normal"} format={() => `${z.approved}/${z.withMeter}`} />
                  </Tooltip>
                ),
              },
              {
                title: "Needs a look", key: "look",
                render: (_, z) => (
                  <>
                    {z.flagged > 0 && <Tag color="orange">{z.flagged} warning{z.flagged > 1 ? "s" : ""}</Tag>}
                    {z.unread > 0 && <Tag>{z.unread} not read</Tag>}
                    {z.rejected > 0 && <Tag color="red">{z.rejected} rejected</Tag>}
                    {z.flagged + z.unread + z.rejected === 0 && "—"}
                  </>
                ),
              },
              {
                title: "Bills", key: "bills",
                render: (_, z) => (
                  <>
                    {z.drafts > 0 && <Tag color="blue">{z.drafts} draft</Tag>}
                    {z.posted > 0 && <Tag color="green">{z.posted} posted</Tag>}
                    {z.released > 0 && <Tag>{z.released} released</Tag>}
                    {z.exceptions > 0 && <Tag color="red">{z.exceptions} not billed</Tag>}
                    {z.drafts + z.posted + z.released + z.exceptions === 0 && "—"}
                  </>
                ),
              },
              {
                title: "", key: "actions", width: 130,
                render: (_, z) => (
                  <RowActions>
                    <PermissionGate permission="waterworks:Reading:Capture"><IconAction title="Enter readings" icon={<EditOutlined />} write onClick={() => void navigate({ to: "/readings/entry" })} /></PermissionGate>
                    <PermissionGate permission="waterworks:Reading:View"><IconAction title="Review readings" icon={<EyeOutlined />} onClick={() => void navigate({ to: "/readings/review" })} /></PermissionGate>
                    <PermissionGate permission="waterworks:Bill Run:Run">
                      <IconAction title={!z.hasSchedule ? "Set the schedule first" : z.approved === 0 ? "No approved readings yet" : "Make bills"} icon={<FileAddOutlined />} write disabled={!z.hasSchedule || z.approved === 0} loading={generate.isPending} onClick={() => void makeBills("Zone", z.zoneId)} />
                    </PermissionGate>
                  </RowActions>
                ),
              },
            ]}
          />
        </Card>
      )}
    </>
  );
}

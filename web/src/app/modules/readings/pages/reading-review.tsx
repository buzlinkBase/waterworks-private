import { useState } from "react";
import { Card, Checkbox, Input, Modal, Select, Typography, notification } from "antd";
import { AlertOutlined, CheckOutlined, CloseOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ReportProblemModal } from "@/app/modules/maintenance/components/report-problem-modal";
import { REQUEST_CREATE } from "@/app/modules/maintenance/constants/permission.const";
import { PageHeader } from "@/shared/components/page-header";
import { formatDate, formatReading } from "@/shared/utils/format";
import { useRoutes, useZones } from "@/app/modules/structure/hooks/use-structure-queries";
import { FlagTags } from "../components/flag-tags";
import { StateTag } from "../components/state-tag";
import { useReadingPeriods, useReadings, useReview } from "../hooks/use-reading-queries";
import type { ReadingListItem, ReadingQuery, ReadingState, ReviewOutcome } from "../models/reading.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const STATES: ReadingState[] = ["Entered", "Approved", "Rejected", "Unread"];

export default function ReadingReview() {
  const { data: periods } = useReadingPeriods();
  const [query, setQuery] = useState<ReadingQuery>({ state: "Entered", page: 1, pageSize: 25 });
  const { data, isLoading, isFetching } = useReadings(query);
  const { data: zones } = useZones();
  const { data: routes } = useRoutes(query.zoneId);
  const review = useReview();
  const [selected, setSelected] = useState<string[]>([]);
  const [rejecting, setRejecting] = useState(false);
  const [reason, setReason] = useState("");
  // Kept while the form closes, so it doesn't empty before it is gone.
  const [problem, setProblem] = useState<ReadingListItem | null>(null);
  const [reporting, setReporting] = useState(false);

  const change = (patch: Partial<ReadingQuery>) => { setQuery((q) => ({ ...q, ...patch, page: 1 })); setSelected([]); };

  const report = (outcomes: ReviewOutcome[], verb: string) => {
    const failed = outcomes.filter((o) => !o.done);
    if (failed.length === 0) notification.success({ message: `${outcomes.length} reading${outcomes.length === 1 ? "" : "s"} ${verb}.` });
    else notification.warning({ message: `${outcomes.length - failed.length} ${verb}, ${failed.length} could not be`, description: [...new Set(failed.map((f) => f.error))].join(" ") });
    setSelected([]);
  };

  return (
    <>
      <PageHeader title="Review readings" subtitle="Check what was entered before it is billed. Readings with a warning are worth a second look." />
      <Card>
        <div className="mb-4 flex flex-wrap items-center gap-2">
          <Select allowClear placeholder="Period" className="w-48" value={query.periodId} onChange={(v) => change({ periodId: v })}
            options={(periods ?? []).map((p) => ({ value: p.id, label: p.name }))} />
          <Select allowClear showSearch optionFilterProp="label" placeholder="Zone" className="w-48" value={query.zoneId}
            onChange={(v) => change({ zoneId: v, routeId: undefined })} options={(zones ?? []).map((z) => ({ value: z.id, label: `${z.name} · ${z.barangayName}` }))} />
          <Select allowClear showSearch optionFilterProp="label" placeholder="Route" className="w-44" value={query.routeId} disabled={!query.zoneId}
            onChange={(v) => change({ routeId: v })} options={(routes ?? []).map((r) => ({ value: r.id, label: r.name }))} />
          <Select allowClear placeholder="Status" className="w-36" value={query.state} onChange={(v) => change({ state: v })}
            options={STATES.map((s) => ({ value: s, label: s === "Unread" ? "Not read" : s }))} />
          <Input.Search allowClear placeholder="Name or account" className="w-56" onSearch={(v) => change({ search: v || undefined })} />
          <Checkbox checked={query.flaggedOnly} onChange={(e) => change({ flaggedOnly: e.target.checked })}>With a warning</Checkbox>
          <PermissionGate permission="waterworks:Reading:Approve">
            <div className="ml-auto flex gap-2">
              <Button icon={<CheckOutlined />} type="primary" disabled={selected.length === 0} loading={review.approve.isPending}
                onClick={async () => report(await review.approve.mutateAsync(selected), "approved")}>
                Approve {selected.length > 0 ? `(${selected.length})` : ""}
              </Button>
              <Button icon={<CloseOutlined />} danger disabled={selected.length === 0} onClick={() => { setReason(""); setRejecting(true); }}>Reject</Button>
            </div>
          </PermissionGate>
        </div>
        <FitTable<ReadingListItem>
          rowKey="id" size="middle" loading={isLoading || isFetching} dataSource={data?.items ?? []}
          locale={{ emptyText: "No readings match." }}
          rowSelection={{ selectedRowKeys: selected, onChange: (keys) => setSelected(keys as string[]) }}
          pagination={{
            current: data?.page ?? 1, pageSize: data?.pageSize ?? 25, total: data?.total ?? 0, showSizeChanger: false,
            showTotal: (total) => `${total.toLocaleString()} readings`, onChange: (page) => setQuery((q) => ({ ...q, page })),
          }}
          columns={[
            { title: "Account", dataIndex: "accountNo", width: 110 },
            { title: "Consumer", dataIndex: "name" },
            { title: "Place", key: "place", render: (_, r) => `${r.zoneName} · ${r.routeName}` },
            { title: "Period", dataIndex: "periodName", width: 130 },
            { title: "Previous", dataIndex: "previousReading", align: "right", render: (v: number) => formatReading(v) },
            { title: "Current", dataIndex: "currentReading", align: "right", render: (v: number | null) => formatReading(v) },
            { title: "Use (m³)", dataIndex: "consumption", align: "right", render: (v: number | null) => formatReading(v) },
            {
              title: "Check", key: "flags",
              render: (_, r) => (
                <>
                  <FlagTags flags={r.flags} />
                  {r.unreadReason && <Typography.Text type="secondary">{r.unreadReason}</Typography.Text>}
                  {r.rejectionReason && <Typography.Text type="danger">{r.rejectionReason}</Typography.Text>}
                </>
              ),
            },
            { title: "Read on", dataIndex: "readOn", render: formatDate },
            { title: "Status", dataIndex: "state", width: 100, render: (v: ReadingState) => <StateTag state={v} /> },
            {
              title: "", key: "problem", width: 56,
              render: (_, r) => (r.flags.length > 0 || r.unreadReason) && (
                <PermissionGate permission={REQUEST_CREATE}><IconAction title="Report a problem with the meter" icon={<AlertOutlined />} write onClick={() => { setProblem(r); setReporting(true); }} /></PermissionGate>
              ),
            },
          ]}
        />
      </Card>
      <ReportProblemModal open={reporting} onClose={() => setReporting(false)} start={problem ? {
        consumerId: problem.consumerId, consumerLabel: `${problem.accountNo} · ${problem.name}`, source: "Reading", problemCode: "METER",
        description: `${problem.periodName}: previous ${formatReading(problem.previousReading)}, current ${formatReading(problem.currentReading)}.${problem.unreadReason ? ` Not read: ${problem.unreadReason}` : ""}`,
      } : undefined} />
      <Modal
        open={rejecting} title={`Reject ${selected.length} reading${selected.length === 1 ? "" : "s"}`} okText="Reject" okButtonProps={{ danger: true, disabled: reason.trim() === "" }}
        confirmLoading={review.reject.isPending} onCancel={() => setRejecting(false)}
        onOk={async () => { report(await review.reject.mutateAsync({ ids: selected, reason: reason.trim() }), "rejected"); setRejecting(false); }}
      >
        <Typography.Paragraph>The reader will see the reason and enter the reading again.</Typography.Paragraph>
        <Input.TextArea rows={3} maxLength={500} value={reason} onChange={(e) => setReason(e.target.value)} placeholder="Why is it rejected?" />
      </Modal>
    </>
  );
}

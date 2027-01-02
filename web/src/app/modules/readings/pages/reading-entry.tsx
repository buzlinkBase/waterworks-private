import { useEffect, useMemo, useRef, useState } from "react";
import { Alert, Card, Dropdown, Input, Progress, Select, Spin, Typography } from "antd";
import type { InputRef } from "antd";
import { Link } from "@tanstack/react-router";
import { EyeInvisibleOutlined, LockOutlined } from "@ant-design/icons";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PageHeader } from "@/shared/components/page-header";
import { formatReading } from "@/shared/utils/format";
import { FlagTags } from "../components/flag-tags";
import { StateTag } from "../components/state-tag";
import { useCapture, useReadingPeriods, useReadingRoutes, useSheet } from "../hooks/use-reading-queries";
import type { CaptureOutcome, ReadingState, SheetRow } from "../models/reading.model";
import { consumptionOf, liveFlags, parseReading, UNREAD_REASONS } from "../utils/reading-math";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

type RowState = Partial<SheetRow> & { error?: string | null };

export default function ReadingEntry() {
  const { data: periods } = useReadingPeriods();
  const { data: routes } = useReadingRoutes();
  const [periodId, setPeriodId] = useState<string | undefined>();
  const [routeId, setRouteId] = useState<string | undefined>();
  const { data: sheet, isLoading, isFetching } = useSheet(periodId, routeId);
  const capture = useCapture(periodId ?? "");

  // What was typed and what the server answered, per consumer, on top of the loaded sheet.
  const [drafts, setDrafts] = useState<Record<string, string>>({});
  const [saved, setSaved] = useState<Record<string, RowState>>({});
  const [saving, setSaving] = useState<Set<string>>(new Set());
  const inputs = useRef<Record<string, InputRef | null>>({});

  // The latest period is the one being read; start there.
  useEffect(() => {
    if (!periodId && periods?.length) setPeriodId((periods.find((p) => !p.isLocked) ?? periods[0]).id);
  }, [periods, periodId]);
  useEffect(() => { setDrafts({}); setSaved({}); }, [periodId, routeId, sheet?.period.id]);

  const locked = sheet?.period.isLocked ?? false;
  const rows: SheetRow[] = useMemo(() => (sheet?.rows ?? []).map((r) => ({ ...r, ...saved[r.consumerId] })), [sheet, saved]);
  const editable = (r: SheetRow) => !locked && r.hasMeter && r.state !== "Approved";
  const read = rows.filter((r) => r.state !== "None").length;
  const flagged = rows.filter((r) => r.flags.length > 0).length;

  const focusNext = (consumerId: string) => {
    const order = rows.filter(editable);
    const next = order[order.findIndex((r) => r.consumerId === consumerId) + 1];
    if (next) inputs.current[next.consumerId]?.focus();
  };

  const apply = (outcome: CaptureOutcome) =>
    setSaved((s) => ({
      ...s,
      [outcome.consumerId]: outcome.error
        ? { error: outcome.error }
        : {
            error: null, readingId: outcome.readingId, state: outcome.state as ReadingState, currentReading: outcome.currentReading,
            previousReading: outcome.previousReading, consumption: outcome.consumption, flags: outcome.flags,
            unreadReason: outcome.state === "Unread" ? s[outcome.consumerId]?.unreadReason ?? null : null,
          },
    }));

  const save = async (row: SheetRow, text: string | undefined, unreadReason?: string) => {
    const { value, valid } = parseReading(text ?? "");
    if (!valid) { setSaved((s) => ({ ...s, [row.consumerId]: { ...s[row.consumerId], error: "Enter a number, like 125 or 125.5." } })); return false; }
    // Nothing typed and nothing changed: leave the row alone.
    if (value === null && !unreadReason) return true;
    if (value !== null && value === row.currentReading && row.state !== "Rejected") return true;

    setSaving((s) => new Set(s).add(row.consumerId));
    try {
      const [outcome] = await capture.mutateAsync([{ consumerId: row.consumerId, currentReading: unreadReason ? null : value, unreadReason: unreadReason ?? null }]);
      apply(outcome);
      if (unreadReason && !outcome.error) setSaved((s) => ({ ...s, [row.consumerId]: { ...s[row.consumerId], unreadReason } }));
      if (!outcome.error) setDrafts((d) => { const { [row.consumerId]: _, ...rest } = d; return rest; });
      return !outcome.error;
    } finally {
      setSaving((s) => { const n = new Set(s); n.delete(row.consumerId); return n; });
    }
  };

  return (
    <>
      <PageHeader title="Reading entry" subtitle="Pick a period and a route, type each meter's reading and press Enter: it saves and moves to the next meter." />
      <Card className="mb-4">
        <div className="flex flex-wrap items-center gap-3">
          <Select
            className="w-56" placeholder="Billing period" value={periodId} onChange={setPeriodId}
            notFoundContent={periods?.length === 0 ? <Link to="/periods">Add a billing period</Link> : undefined}
            options={(periods ?? []).map((p) => ({ value: p.id, label: `${p.name}${p.isLocked ? " (locked)" : ""}` }))}
          />
          <Select
            className="w-80" showSearch optionFilterProp="label" placeholder="Route" value={routeId} onChange={setRouteId}
            options={(routes ?? []).map((r) => ({ value: r.id, label: `${r.barangayName} · ${r.zoneName} · ${r.name}` }))}
          />
          {sheet && (
            <div className="ml-auto flex items-center gap-4">
              <Progress type="line" className="w-48" percent={rows.length ? Math.round((read / rows.length) * 100) : 0} format={() => `${read} / ${rows.length}`} />
              {flagged > 0 && <Typography.Text type="warning">{flagged} need a look</Typography.Text>}
            </div>
          )}
        </div>
      </Card>

      {periods?.length === 0 ? (
        <Alert type="info" showIcon message="There is no billing period yet." description={<Link to="/periods">Add the month under Billing periods.</Link>} />
      ) : !periodId || !routeId ? (
        <Alert type="info" showIcon message="Choose a period and a route to start reading." />
      ) : isLoading ? (
        <div className="flex h-48 items-center justify-center"><Spin /></div>
      ) : (
        <>
          {locked && <Alert className="mb-4" type="info" showIcon icon={<LockOutlined />} message={`${sheet?.period.name} is locked: readings can't be changed.`} />}
          <Card>
            <FitTable<SheetRow>
              rowKey="consumerId" size="small" loading={isFetching && !isLoading} dataSource={rows} pagination={false}
              locale={{ emptyText: "No active consumer on this route." }}
              columns={[
                { title: "#", dataIndex: "sequence", width: 50 },
                { title: "Account", dataIndex: "accountNo", width: 110 },
                {
                  title: "Consumer", key: "name",
                  render: (_, r) => (<div><div>{r.name}</div>{r.address && <Typography.Text type="secondary" className="text-xs">{r.address}</Typography.Text>}</div>),
                },
                { title: "Meter", dataIndex: "meterNo", width: 100, render: (v: string | null) => v ?? <Typography.Text type="danger">No meter</Typography.Text> },
                { title: "Previous", dataIndex: "previousReading", align: "right", width: 100, render: (v: number | null) => formatReading(v) },
                { title: "Average", dataIndex: "averageConsumption", align: "right", width: 90, render: (v: number | null) => <Typography.Text type="secondary">{formatReading(v)}</Typography.Text> },
                {
                  title: "Reading", key: "reading", width: 150,
                  render: (_, r) => {
                    if (!r.hasMeter) return "—";
                    const draft = drafts[r.consumerId];
                    return (
                      <Input
                        ref={(el) => { inputs.current[r.consumerId] = el; }}
                        inputMode="decimal" aria-label={`Reading for ${r.name}`} disabled={!editable(r)}
                        status={saved[r.consumerId]?.error ? "error" : undefined}
                        value={draft ?? (r.currentReading !== null ? String(r.currentReading) : "")}
                        placeholder={r.state === "Unread" ? "Not read" : ""}
                        onChange={(e) => setDrafts((d) => ({ ...d, [r.consumerId]: e.target.value }))}
                        onPressEnter={async () => { if (await save(r, draft)) focusNext(r.consumerId); }}
                        onBlur={() => { if (draft !== undefined) void save(r, draft); }}
                        suffix={saving.has(r.consumerId) ? <Spin size="small" /> : undefined}
                      />
                    );
                  },
                },
                {
                  title: "Use (m³)", key: "use", align: "right", width: 100,
                  render: (_, r) => {
                    const typed = drafts[r.consumerId];
                    const { value } = typed !== undefined ? parseReading(typed) : { value: r.currentReading };
                    const use = typed !== undefined ? consumptionOf(r.previousReading, value) : r.consumption;
                    return use === null ? "—" : formatReading(use);
                  },
                },
                {
                  title: "Check", key: "flags",
                  render: (_, r) => {
                    const typed = drafts[r.consumerId];
                    const flags = typed !== undefined ? liveFlags(r.previousReading, parseReading(typed).value, r.averageConsumption) : r.flags;
                    return (
                      <>
                        <FlagTags flags={flags} />
                        {saved[r.consumerId]?.error && <Typography.Text type="danger" className="text-xs">{saved[r.consumerId]?.error}</Typography.Text>}
                        {r.state === "Rejected" && r.rejectionReason && <Typography.Text type="danger" className="text-xs">Rejected: {r.rejectionReason}</Typography.Text>}
                        {r.state === "Unread" && r.unreadReason && <Typography.Text type="secondary" className="text-xs">{r.unreadReason}</Typography.Text>}
                      </>
                    );
                  },
                },
                { title: "Status", dataIndex: "state", width: 100, render: (v: ReadingState) => <StateTag state={v} /> },
                {
                  title: "", key: "unread", width: 56,
                  render: (_, r) => editable(r) && (
                    <Dropdown
                      trigger={["click"]}
                      menu={{ items: UNREAD_REASONS.map((reason) => ({ key: reason, label: reason })), onClick: ({ key }) => void save(r, "", key) }}
                    >
                      <span className="inline-flex"><IconAction title="Not read" icon={<EyeInvisibleOutlined />} write /></span>
                    </Dropdown>
                  ),
                },
              ]}
            />
          </Card>
        </>
      )}
    </>
  );
}

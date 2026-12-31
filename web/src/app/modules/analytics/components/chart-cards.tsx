import { useState, type ReactNode } from "react";
import { Card, Empty, Segmented, Skeleton, Table } from "antd";
import type { ChartKind } from "../constants/areas.const";
import type { AnalyticsBreakdown, AnalyticsColumn, AnalyticsPoint, AnalyticsRow } from "../models/analytics.model";
import { formatValue } from "../utils/analytics-format";
import { formatPeriod } from "../utils/analytics-search";
import { openProps, type Open } from "./chart-parts";
import { RankedChart } from "./ranked-chart";
import { TrendChart } from "./trend-chart";

const CHARTED_ROWS = 10;

/** A titled figure that can also be read as a table, for exact values, a keyboard or a screen reader. */
function TwoViewCard({ title, isEmpty, chart, table, className = "" }: { title: string; isEmpty: boolean; chart: ReactNode; table: ReactNode; className?: string }) {
  const [view, setView] = useState<"Chart" | "Table">("Chart");
  return (
    <Card size="small" title={title} className={`h-full min-w-0 ${className}`} extra={!isEmpty && <Segmented size="small" aria-label={`${title}: view`} value={view} onChange={setView} options={["Chart", "Table"]} />}>
      {isEmpty ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Nothing in this period" /> : view === "Chart" ? chart : table}
    </Card>
  );
}

export const LoadingCard = () => <Card size="small" className="h-full"><Skeleton active paragraph={{ rows: 6 }} /></Card>;

interface TrendCardProps {
  title: string; kind: ChartKind; points: AnalyticsPoint[]; series: AnalyticsColumn[]; currency: string; className?: string;
  open: (month: string, series: AnalyticsColumn) => Open;
}

export function TrendCard({ title, kind, points, series, currency, className, open }: TrendCardProps) {
  return (
    <TwoViewCard title={title} className={className} isEmpty={points.every((p) => series.every((s) => !p.values[s.key]))}
      chart={<TrendChart kind={kind} points={points} series={series} currency={currency} open={open} />}
      table={
        <Table<AnalyticsPoint> size="small" rowKey="period" pagination={false} scroll={{ x: true, y: 256 }} dataSource={points}
          columns={[
            { title: "Month", dataIndex: "period", render: formatPeriod },
            ...series.map((s) => ({
              title: s.label, key: s.key, align: "right" as const,
              render: (_: unknown, p: AnalyticsPoint) => {
                const text = formatValue(p.values[s.key], s.unit, currency);
                const action = p.values[s.key] ? open(p.period, s) : undefined;
                return action ? <a {...openProps(action)} className="tabular-nums">{text}</a> : <span className="tabular-nums">{text}</span>;
              },
            })),
          ]} />
      } />
  );
}

interface BreakdownCardProps { breakdown: AnalyticsBreakdown; bars?: string[]; currency: string; className?: string; open: (row: AnalyticsRow) => Open }

export function BreakdownCard({ breakdown, bars, currency, className, open }: BreakdownCardProps) {
  const { title, rows, columns } = breakdown;
  const chosen = columns.filter((c) => bars?.includes(c.key));
  const charted = chosen.length > 0 ? chosen : columns.slice(0, 1);
  const withBars = rows.filter((r) => charted.some((c) => r.values[c.key]));
  return (
    <TwoViewCard title={title} className={className} isEmpty={rows.every((r) => Object.values(r.values).every((v) => v === 0))}
      chart={
        <>
          <RankedChart rows={withBars.slice(0, CHARTED_ROWS)} columns={charted} currency={currency} open={open} />
          {withBars.length > CHARTED_ROWS && <div className="mt-2 text-xs text-(--ant-color-text-secondary)">The first {CHARTED_ROWS} of {withBars.length}. Table shows them all.</div>}
        </>
      }
      table={
        <Table<AnalyticsRow> size="small" rowKey="key" scroll={{ x: true }} dataSource={rows} pagination={{ pageSize: 10, size: "small", hideOnSinglePage: true, showSizeChanger: false }}
          onRow={(row) => ({ ...openProps(open(row)), className: open(row) ? "cursor-pointer" : "" })}
          columns={[
            { title: "Name", dataIndex: "label" },
            ...columns.map((c) => ({
              title: c.label, key: c.key, align: "right" as const, sorter: (a: AnalyticsRow, b: AnalyticsRow) => (a.values[c.key] ?? 0) - (b.values[c.key] ?? 0),
              render: (_: unknown, r: AnalyticsRow) => <span className="tabular-nums">{formatValue(r.values[c.key], c.unit, currency)}</span>,
            })),
          ]} />
      } />
  );
}

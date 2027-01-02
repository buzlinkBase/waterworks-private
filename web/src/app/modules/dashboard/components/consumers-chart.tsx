import type { ReactNode } from "react";
import { Card, Empty } from "antd";
import { Cell, Pie, PieChart, ResponsiveContainer, Tooltip } from "recharts";
import { ChartTooltip } from "@/app/modules/analytics/components/chart-parts";
import { useChartTheme } from "@/app/modules/analytics/components/chart-theme";
import type { AnalyticsColumn, ConsumerCounts } from "@/app/modules/analytics/models/analytics.model";

const COUNT: AnalyticsColumn[] = [{ key: "value", label: "Consumers", unit: "Count" }];

/** In color order. */
const STATES: { key: keyof ConsumerCounts; label: string }[] = [
  { key: "active", label: "Active" },
  { key: "disconnected", label: "Disconnected" },
  { key: "applicants", label: "Applicants" },
  { key: "closed", label: "Closed" },
];

interface Props {
  counts: ConsumerCounts;
  /** Wraps a count in the link that lists those consumers. */
  link: (state: keyof ConsumerCounts, figure: ReactNode) => ReactNode;
}

/** Every consumer on file by status: a ring, and beside each name its count, which opens the list. */
export function ConsumersChart({ counts, link }: Props) {
  const theme = useChartTheme(STATES.length);
  const parts = STATES.map((s, i) => ({ ...s, value: counts[s.key], color: theme.series[i] }));
  const total = parts.reduce((sum, p) => sum + p.value, 0);
  return (
    <Card size="small" title="Consumers by status" className="h-full min-w-0">
      {total === 0 ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No consumers yet" /> : (
        <>
          <div className="relative h-48">
            <div className="absolute inset-0 flex flex-col items-center justify-center">
              <span className="text-2xl font-semibold leading-tight">{total.toLocaleString("en-PH")}</span>
              <span className="text-xs text-(--ant-color-text-secondary)">on file</span>
            </div>
            <ResponsiveContainer width="100%" height="100%">
              <PieChart>
                {/* The stroke in the card's color leaves a gap between the parts. */}
                <Pie data={parts.filter((p) => p.value > 0)} dataKey="value" nameKey="label" innerRadius="68%" outerRadius="96%" startAngle={90} endAngle={-270} stroke={theme.surface} strokeWidth={2} isAnimationActive={false}>
                  {parts.filter((p) => p.value > 0).map((p) => <Cell key={p.key} fill={p.color} />)}
                </Pie>
                <Tooltip content={({ active, payload }) => {
                  const part = payload?.[0]?.payload as (typeof parts)[number] | undefined;
                  return part ? <ChartTooltip active={active} payload={[{ dataKey: "value", value: part.value, color: part.color }]} title={part.label} series={COUNT} currency="" canOpen={false} /> : null;
                }} />
              </PieChart>
            </ResponsiveContainer>
          </div>
          <ul className="m-0 mt-3 grid list-none grid-cols-2 gap-x-6 gap-y-1 p-0 text-xs">
            {parts.map((p) => (
              <li key={p.key} className="flex items-center gap-1.5">
                <svg aria-hidden width="10" height="10" className="shrink-0"><rect width="10" height="10" rx="2" fill={p.color} /></svg>
                <span className="truncate text-(--ant-color-text-secondary)">{p.label}</span>
                <span className="ml-auto font-medium tabular-nums">{link(p.key, p.value.toLocaleString("en-PH"))}</span>
              </li>
            ))}
          </ul>
        </>
      )}
    </Card>
  );
}

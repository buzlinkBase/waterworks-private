import { Bar, BarChart, CartesianGrid, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import type { ChartKind } from "../constants/areas.const";
import type { AnalyticsColumn, AnalyticsPoint } from "../models/analytics.model";
import { formatAxis } from "../utils/analytics-format";
import { formatPeriod } from "../utils/analytics-search";
import { ChartTooltip, Legend, type Open } from "./chart-parts";
import { useChartTheme } from "./chart-theme";

interface Props {
  kind: ChartKind;
  points: AnalyticsPoint[];
  /** In color order, all of one unit: one chart, one axis. */
  series: AnalyticsColumn[];
  currency: string;
  open: (month: string, series: AnalyticsColumn) => Open;
}

/** Figures by month. Clicking a bar opens that part of that month; on a line, the month under the pointer. */
export function TrendChart({ kind, points, series, currency, open }: Props) {
  const theme = useChartTheme(series.length);
  const canOpen = points.length > 0 && series.some((s) => open(points[0].period, s));
  const data = points.map((p) => ({ period: p.period, ...p.values }));
  const margin = { top: 8, right: 12, bottom: 0, left: 0 };
  const axes = (
    <>
      <CartesianGrid vertical={false} stroke={theme.grid} />
      <XAxis dataKey="period" tickFormatter={formatPeriod} tickLine={false} axisLine={{ stroke: theme.grid }} tick={{ fill: theme.text, fontSize: 12 }} minTickGap={12} />
      <YAxis width={64} tickLine={false} axisLine={false} tick={{ fill: theme.text, fontSize: 12 }} allowDecimals={series[0].unit !== "Count"}
        tickFormatter={(v: number) => formatAxis(v, series[0].unit, currency)} />
      <Tooltip cursor={kind === "line" ? { stroke: theme.grid } : { fill: theme.hover }}
        content={(p) => <ChartTooltip active={p.active} payload={p.payload} title={formatPeriod(String(p.label ?? ""))} series={series} currency={currency} showTotal={kind === "stacked"} canOpen={canOpen} />} />
    </>
  );
  return (
    <>
      <Legend series={series} colors={theme.series} />
      <div className={`h-64 w-full ${canOpen ? "cursor-pointer" : ""}`}>
        <ResponsiveContainer width="100%" height="100%">
          {kind === "line" ? (
            <LineChart data={data} margin={margin} onClick={(state) => {
              const month = points[Number(state.activeTooltipIndex ?? NaN)]?.period;
              if (month) series.map((s) => open(month, s)).find(Boolean)?.();
            }}>
              {axes}
              {series.map((s, i) => (
                <Line key={s.key} type="linear" dataKey={s.key} stroke={theme.series[i]} strokeWidth={2} isAnimationActive={false}
                  dot={{ r: 4, strokeWidth: 2, stroke: theme.surface, fill: theme.series[i] }} activeDot={{ r: 5, strokeWidth: 2, stroke: theme.surface }} />
              ))}
            </LineChart>
          ) : (
            <BarChart data={data} margin={margin} barGap={2}>
              {axes}
              {series.map((s, i) => (
                // The stroke in the card's color leaves a gap between touching bars.
                <Bar key={s.key} dataKey={s.key} fill={theme.series[i]} stackId={kind === "stacked" ? "total" : undefined} stroke={theme.surface} strokeWidth={1}
                  radius={kind === "bar" || i === series.length - 1 ? [4, 4, 0, 0] : 0} maxBarSize={36} isAnimationActive={false}
                  onClick={(_, index) => open(points[index].period, s)?.()} />
              ))}
            </BarChart>
          )}
        </ResponsiveContainer>
      </div>
    </>
  );
}

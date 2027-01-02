import { Bar, BarChart, CartesianGrid, LabelList, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import type { AnalyticsColumn, AnalyticsRow } from "../models/analytics.model";
import { formatAxis } from "../utils/analytics-format";
import { ChartTooltip, Legend, type Open } from "./chart-parts";
import { useChartTheme } from "./chart-theme";

const LABEL_LENGTH = 22;
const shorten = (label: string) => (label.length > LABEL_LENGTH ? `${label.slice(0, LABEL_LENGTH - 1)}…` : label);

interface Props { rows: AnalyticsRow[]; columns: AnalyticsColumn[]; currency: string; open: (row: AnalyticsRow) => Open }

/** Rows of a breakdown as sideways bars, which leaves room for their names. */
export function RankedChart({ rows, columns, currency, open }: Props) {
  const theme = useChartTheme(columns.length);
  const row = (key: unknown) => rows.find((r) => r.key === key);
  const unit = columns[0].unit;
  return (
    <>
      <Legend series={columns} colors={theme.series} />
      <ResponsiveContainer width="100%" height={rows.length * (columns.length > 1 ? 12 + 16 * columns.length : 32) + 32}>
        <BarChart layout="vertical" data={rows.map((r) => ({ key: r.key, ...r.values }))} margin={{ top: 0, right: 64, bottom: 0, left: 0 }} barGap={2} className="cursor-pointer">
          <CartesianGrid horizontal={false} stroke={theme.grid} />
          <XAxis type="number" tickLine={false} axisLine={false} tick={{ fill: theme.text, fontSize: 12 }} allowDecimals={unit !== "Count"} tickFormatter={(v: number) => formatAxis(v, unit, currency)} />
          <YAxis type="category" dataKey="key" width={150} tickLine={false} axisLine={{ stroke: theme.grid }} tick={{ fill: theme.text, fontSize: 12 }} interval={0} tickFormatter={(key: string) => shorten(row(key)?.label ?? "")} />
          <Tooltip cursor={{ fill: theme.hover }}
            content={(p) => <ChartTooltip active={p.active} payload={p.payload} title={row(p.label)?.label ?? ""} series={columns} currency={currency} canOpen />} />
          {columns.map((c, i) => (
            <Bar key={c.key} dataKey={c.key} fill={theme.series[i]} stroke={theme.surface} strokeWidth={1} radius={[0, 4, 4, 0]} maxBarSize={18} isAnimationActive={false} onClick={(_, index) => open(rows[index])?.()}>
              {columns.length === 1 && <LabelList dataKey={c.key} position="right" fill={theme.text} fontSize={12} formatter={(v) => formatAxis(Number(v ?? 0), unit, currency)} />}
            </Bar>
          ))}
        </BarChart>
      </ResponsiveContainer>
    </>
  );
}

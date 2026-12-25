import { Empty, theme } from "antd";
import { Bar, BarChart, CartesianGrid, Legend, Line, ComposedChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";

const monthLabel = (m: string) => new Date(`${m}-01T00:00:00`).toLocaleDateString("en-US", { month: "short", year: "2-digit" });
const compact = (n: number) => new Intl.NumberFormat("en-PH", { notation: "compact", maximumFractionDigits: 1 }).format(n);

/** Fixed, because the theme tints its own grays with the company color. It shows on a light and a dark page. */
const MUTED = "#98a0aa";

interface Series<T> {
  key: keyof T & string;
  name: string;
  /** Muted is what the other is measured against. A gray, so the two stay apart whatever color the company's theme has. */
  muted?: boolean;
}

interface MonthChartProps<T> {
  data: T[];
  series: Series<T>[];
  format: (value: number) => string;
  /** Rates read better as a line; amounts and counts as columns. */
  line?: boolean;
  percent?: boolean;
  empty: string;
  height?: number;
}

/** One or two measures of the same kind for each month, on one scale. */
export function MonthChart<T extends { month: string }>({ data, series, format, line, percent, empty, height = 260 }: MonthChartProps<T>) {
  const { token } = theme.useToken();
  if (data.every((d) => series.every((s) => !d[s.key]))) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={empty} />;
  const color = (s: Series<T>) => (s.muted ? MUTED : token.colorPrimary);
  const tick = { fill: token.colorTextSecondary, fontSize: 12 };
  return (
    <ResponsiveContainer width="100%" height={height}>
      <ComposedChart data={data.map((d) => ({ ...d, label: monthLabel(d.month) }))} margin={{ top: 8, right: 16, bottom: 0, left: 0 }} barGap={2}>
        <CartesianGrid stroke={token.colorBorderSecondary} vertical={false} />
        <XAxis dataKey="label" tick={tick} interval="equidistantPreserveStart" />
        <YAxis tickFormatter={percent ? (v: number) => `${v}%` : compact} tick={tick} width={48} allowDecimals={false}
          domain={percent ? [0, (max: number) => Math.max(100, Math.ceil(max / 10) * 10)] : undefined} />
        <Tooltip formatter={(v) => format(Number(v))} contentStyle={{ background: token.colorBgElevated, borderColor: token.colorBorderSecondary }} cursor={{ fill: token.colorFillQuaternary }} />
        {series.length > 1 && <Legend formatter={(name) => <span style={{ color: token.colorText }}>{name}</span>} />}
        {series.map((s) => line
          ? <Line key={s.key} dataKey={(d: T) => d[s.key]} name={s.name} stroke={color(s)} strokeWidth={2} dot={{ r: 4, fill: color(s), stroke: token.colorBgContainer, strokeWidth: 2 }} />
          : <Bar key={s.key} dataKey={(d: T) => d[s.key]} name={s.name} fill={color(s)} maxBarSize={24} radius={[4, 4, 0, 0]} />)}
      </ComposedChart>
    </ResponsiveContainer>
  );
}

/** A horizontal bar for each name, longest first: where the money or the water goes. */
export function BreakdownBar({ items, money = true, unit, label, height }: { items: { name: string; value: number }[]; money?: boolean; unit?: string; label?: string; height?: number }) {
  const currency = useCurrency();
  const { token } = theme.useToken();
  if (items.length === 0) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Nothing yet." />;
  const shown = items.slice(0, 8);
  return (
    <ResponsiveContainer width="100%" height={height ?? Math.max(120, shown.length * 34 + 20)}>
      <BarChart data={shown} layout="vertical" margin={{ top: 0, right: 16, bottom: 0, left: 0 }}>
        <CartesianGrid stroke={token.colorBorderSecondary} horizontal={false} />
        <XAxis type="number" tickFormatter={compact} allowDecimals={money} tick={{ fill: token.colorTextSecondary, fontSize: 12 }} />
        <YAxis type="category" dataKey="name" width={110} tick={{ fill: token.colorTextSecondary, fontSize: 12 }} />
        <Tooltip formatter={(v) => (money ? formatMoney(Number(v), currency) : `${Number(v).toLocaleString()}${unit ? ` ${unit}` : ""}`)} />
        <Bar dataKey="value" name={money ? "Amount" : (label ?? "Used")} fill={token.colorPrimary} maxBarSize={24} radius={[0, 4, 4, 0]} />
      </BarChart>
    </ResponsiveContainer>
  );
}

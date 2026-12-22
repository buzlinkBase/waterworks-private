import { Empty, theme } from "antd";
import { Bar, BarChart, CartesianGrid, Legend, Line, ComposedChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import type { MonthPoint } from "../models/analytics.model";

const monthLabel = (m: string) => new Date(`${m}-01T00:00:00`).toLocaleDateString("en-US", { month: "short", year: "2-digit" });
const compact = (n: number) => new Intl.NumberFormat("en-PH", { notation: "compact", maximumFractionDigits: 1 }).format(n);

/** Billed against collected for each month, with the collection efficiency as a line. Colors come from the company's theme. */
export function TrendChart({ months, height = 280 }: { months: MonthPoint[]; height?: number }) {
  const currency = useCurrency();
  const { token } = theme.useToken();
  if (months.every((m) => m.billed === 0 && m.collected === 0)) return <Empty description="No bills or payments in these months yet." />;
  const data = months.map((m) => ({ ...m, label: monthLabel(m.month) }));
  return (
    <ResponsiveContainer width="100%" height={height}>
      <ComposedChart data={data} margin={{ top: 8, right: 8, bottom: 0, left: 0 }}>
        <CartesianGrid strokeDasharray="3 3" stroke={token.colorBorderSecondary} vertical={false} />
        <XAxis dataKey="label" tick={{ fill: token.colorTextSecondary, fontSize: 12 }} />
        <YAxis yAxisId="money" tickFormatter={compact} tick={{ fill: token.colorTextSecondary, fontSize: 12 }} width={48} />
        <YAxis yAxisId="pct" orientation="right" domain={[0, (max: number) => Math.max(100, Math.ceil(max / 10) * 10)]} unit="%" tick={{ fill: token.colorTextSecondary, fontSize: 12 }} width={44} />
        <Tooltip formatter={(v, name) => (name === "Efficiency" ? `${v}%` : formatMoney(Number(v), currency))} />
        <Legend />
        <Bar yAxisId="money" dataKey="billed" name="Billed" fill={token.colorPrimary} radius={[3, 3, 0, 0]} />
        <Bar yAxisId="money" dataKey="collected" name="Collected" fill={token.colorSuccess} radius={[3, 3, 0, 0]} />
        <Line yAxisId="pct" dataKey="efficiency" name="Efficiency" stroke={token.colorWarning} strokeWidth={2} dot connectNulls />
      </ComposedChart>
    </ResponsiveContainer>
  );
}

/** A horizontal bar for each name, longest first: where the money or the water goes. */
export function BreakdownBar({ items, money = true, unit, height }: { items: { name: string; value: number }[]; money?: boolean; unit?: string; height?: number }) {
  const currency = useCurrency();
  const { token } = theme.useToken();
  if (items.length === 0) return <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Nothing yet." />;
  const shown = items.slice(0, 8);
  return (
    <ResponsiveContainer width="100%" height={height ?? Math.max(120, shown.length * 34 + 20)}>
      <BarChart data={shown} layout="vertical" margin={{ top: 0, right: 16, bottom: 0, left: 0 }}>
        <CartesianGrid strokeDasharray="3 3" stroke={token.colorBorderSecondary} horizontal={false} />
        <XAxis type="number" tickFormatter={compact} tick={{ fill: token.colorTextSecondary, fontSize: 12 }} />
        <YAxis type="category" dataKey="name" width={110} tick={{ fill: token.colorTextSecondary, fontSize: 12 }} />
        <Tooltip formatter={(v) => (money ? formatMoney(Number(v), currency) : `${Number(v).toLocaleString()}${unit ? ` ${unit}` : ""}`)} />
        <Bar dataKey="value" name={money ? "Amount" : "Used"} fill={token.colorPrimary} radius={[0, 3, 3, 0]} />
      </BarChart>
    </ResponsiveContainer>
  );
}

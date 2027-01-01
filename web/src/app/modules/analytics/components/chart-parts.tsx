import type { KeyboardEvent } from "react";
import type { AnalyticsColumn } from "../models/analytics.model";
import { formatValue } from "../utils/analytics-format";

/** What clicking a figure does. Undefined: it opens nothing, and looks plain. */
export type Open = (() => void) | undefined;

/** Lets a card or row be opened with the mouse, Enter or Space. */
export const openProps = (open: Open) => open && {
  role: "button", tabIndex: 0, onClick: open,
  onKeyDown: (e: KeyboardEvent) => {
    if (e.key !== "Enter" && e.key !== " ") return;
    e.preventDefault();
    open();
  },
};

const Swatch = ({ color }: { color?: string }) => <svg aria-hidden width="10" height="10" className="shrink-0"><rect width="10" height="10" rx="2" fill={color} /></svg>;

/** Names the colors. A chart with one series is named by its title. */
export function Legend({ series, colors }: { series: AnalyticsColumn[]; colors: readonly string[] }) {
  if (series.length < 2) return null;
  return (
    <ul className="m-0 mb-2 flex list-none flex-wrap gap-x-4 gap-y-1 p-0 text-xs text-(--ant-color-text-secondary)">
      {series.map((s, i) => <li key={s.key} className="flex items-center gap-1.5"><Swatch color={colors[i]} />{s.label}</li>)}
    </ul>
  );
}

interface TooltipProps {
  active?: boolean;
  payload?: ReadonlyArray<{ dataKey?: unknown; value?: unknown; color?: string }>;
  title: string; series: AnalyticsColumn[]; currency: string; showTotal?: boolean; canOpen: boolean;
}

export function ChartTooltip({ active, payload, title, series, currency, showTotal, canOpen }: TooltipProps) {
  if (!active || !payload?.length) return null;
  const total = payload.reduce((sum, p) => sum + Number(p.value ?? 0), 0);
  return (
    <div className="max-w-72 rounded-md border border-solid border-(--ant-color-border-secondary) bg-(--ant-color-bg-elevated) px-3 py-2 text-xs shadow-md">
      <div className="mb-1 font-semibold">{title}</div>
      {payload.map((p) => {
        const s = series.find((x) => x.key === p.dataKey) ?? series[0];
        return (
          <div key={String(p.dataKey)} className="flex items-center gap-2">
            <Swatch color={p.color} /><span className="text-(--ant-color-text-secondary)">{s.label}</span>
            <span className="ml-auto pl-4 font-medium tabular-nums">{formatValue(Number(p.value ?? 0), s.unit, currency)}</span>
          </div>
        );
      })}
      {showTotal && payload.length > 1 && (
        <div className="mt-1 flex gap-2 border-0 border-t border-solid border-(--ant-color-border-secondary) pt-1">
          <span className="text-(--ant-color-text-secondary)">Total</span><span className="ml-auto pl-4 font-semibold tabular-nums">{formatValue(total, series[0].unit, currency)}</span>
        </div>
      )}
      {canOpen && <div className="mt-1 text-(--ant-color-text-tertiary)">Click to see what it is made of</div>}
    </div>
  );
}

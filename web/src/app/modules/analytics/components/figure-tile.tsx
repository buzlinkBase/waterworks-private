import { ArrowDownOutlined, ArrowUpOutlined, MinusOutlined } from "@ant-design/icons";
import { Card, Typography } from "antd";
import type { AnalyticsKpi } from "../models/analytics.model";
import { formatHeadline, formatValue, kpiChange, type KpiDirection } from "../utils/analytics-format";
import { openProps, type Open } from "./chart-parts";

const TONE = { good: "success", bad: "danger", neutral: "secondary" } as const;
const ARROW = { up: ArrowUpOutlined, down: ArrowDownOutlined, flat: MinusOutlined };

/** A headline figure and its change since the period before. An arrow and words carry the change, not only its color. */
export function FigureTile({ kpi, direction, currency, open }: { kpi: AnalyticsKpi; direction?: KpiDirection; currency: string; open: Open }) {
  const change = kpiChange(kpi, direction);
  const Arrow = change && ARROW[change.trend];
  return (
    <Card size="small" className={`h-full min-w-0 ${open ? "cursor-pointer transition-colors hover:border-(--ant-color-primary)!" : ""}`} {...openProps(open)}>
      <div className="text-xs text-(--ant-color-text-secondary)">{kpi.label}</div>
      <div className="mt-1 text-xl font-semibold leading-tight tabular-nums" title={formatValue(kpi.value, kpi.unit, currency)}>{formatHeadline(kpi.value, kpi.unit, currency)}</div>
      <div className="mt-1 text-xs">
        {change && Arrow
          ? <><Typography.Text type={TONE[change.tone]} className="text-xs!"><Arrow aria-hidden /> {change.text}</Typography.Text> <span className="text-(--ant-color-text-secondary)">vs period before</span></>
          : <span className="text-(--ant-color-text-secondary)">{kpi.isNow ? "Today" : "Nothing to compare"}</span>}
      </div>
    </Card>
  );
}

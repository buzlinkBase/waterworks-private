import type { ReactNode } from "react";
import { Card, Statistic } from "antd";

interface Props {
  title: string;
  value: ReactNode;
  hint?: ReactNode;
  /** Reads as a warning when set: money owed, work waiting. */
  warn?: boolean;
  /** Wraps the figure in the link that opens what it is made of. */
  link?: (figure: ReactNode) => ReactNode;
}

/** One figure with its label and, optionally, a line of context under it. */
export function KpiTile({ title, value, hint, warn, link }: Props) {
  return (
    <Card size="small" className="h-full">
      <Statistic title={title} valueRender={link} value={value as string | number} valueStyle={warn ? { color: "var(--ant-color-warning)" } : undefined} />
      {hint && <div className="mt-1 text-xs opacity-65">{hint}</div>}
    </Card>
  );
}

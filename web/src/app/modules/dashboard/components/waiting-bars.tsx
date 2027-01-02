import type { ReactNode } from "react";
import { Link } from "@tanstack/react-router";
import { useChartTheme } from "@/app/modules/analytics/components/chart-theme";

interface Waiting { label: string; count: number; to: string; search?: Record<string, string> }

/** Work waiting on someone, as bars on one scale. Each opens its list. */
export function WaitingBars({ items }: { items: Waiting[] }): ReactNode {
  const theme = useChartTheme(1);
  const most = Math.max(1, ...items.map((i) => i.count));
  return (
    <ul className="m-0 flex list-none flex-col gap-4 p-0">
      {items.map((i) => (
        <li key={i.label}>
          <Link to={i.to as "/home"} search={i.search as never} className="block text-inherit!">
            <span className="flex items-baseline justify-between gap-3">
              <span>{i.label}</span><span className="text-xl font-semibold">{i.count.toLocaleString("en-PH")}</span>
            </span>
            <svg aria-hidden className="mt-1 block h-3 w-full">
              <rect width="100%" height="100%" rx="4" fill={theme.hover} />
              {i.count > 0 && <rect width={`${(100 * i.count) / most}%`} height="100%" rx="4" fill={theme.series[0]} />}
            </svg>
          </Link>
        </li>
      ))}
    </ul>
  );
}

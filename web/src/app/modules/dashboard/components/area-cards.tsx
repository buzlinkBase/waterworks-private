import { Alert } from "antd";
import { useNavigate } from "@tanstack/react-router";
import { BreakdownCard, LoadingCard, TrendCard } from "@/app/modules/analytics/components/chart-cards";
import { AREAS, seriesDrill, type ChartKind } from "@/app/modules/analytics/constants/areas.const";
import { useAnalytics } from "@/app/modules/analytics/hooks/use-analytics-queries";
import type { AnalyticsArea, AnalyticsDrill, AnalyticsFilter } from "@/app/modules/analytics/models/analytics.model";
import { formatPeriod } from "@/app/modules/analytics/utils/analytics-search";

interface AreaProps { area: AnalyticsArea; filter: AnalyticsFilter; title: string; currency: string }

/** Opens a figure on its Analytics page, where the list of what it is made of lives. */
function useOpenFigure(filter: AnalyticsFilter) {
  const navigate = useNavigate();
  return (area: AnalyticsArea, title: string, drill: AnalyticsDrill | null) =>
    drill ? () => void navigate({ to: `/analytics/${area}` as "/home", search: { ...filter, ...drill, title } as never }) : undefined;
}

const Failed = ({ title, retry }: { title: string; retry: () => void }) => <Alert type="error" showIcon className="self-start" message={`Couldn't load "${title}".`} action={<a onClick={retry}>Retry</a>} />;

interface TrendProps extends AreaProps {
  kind: ChartKind;
  /** Keys in color order; one ending in "*" takes every series that starts so. */
  series: string[];
  /** Series whose records another page lists, under the same key. */
  listedOn?: Record<string, AnalyticsArea>;
}

/** A chart by month of an Analytics page. */
export function AreaTrend({ area, filter, title, currency, kind, series, listedOn }: TrendProps) {
  const { data, isError, refetch } = useAnalytics(area, filter);
  const open = useOpenFigure(filter);
  if (isError) return <Failed title={title} retry={() => void refetch()} />;
  if (!data) return <LoadingCard />;
  const columns = series.flatMap((key) => data.seriesDefinitions.filter((s) => (key.endsWith("*") ? s.key.startsWith(key.slice(0, -1)) : s.key === key)));
  return (
    <TrendCard title={title} kind={kind} points={columns.length > 0 ? data.series : []} series={columns} currency={currency}
      open={(month, s) => {
        const page = listedOn?.[s.key] ?? area;
        const drill = seriesDrill(AREAS[page], s.key);
        return open(page, `${s.label}, ${formatPeriod(month)}`, drill && { ...drill, month });
      }} />
  );
}

/** One breakdown of an Analytics page, as bars. */
export function AreaBreakdown({ area, filter, title, currency, breakdown }: AreaProps & { breakdown: string }) {
  const { data, isError, refetch } = useAnalytics(area, filter);
  const open = useOpenFigure(filter);
  if (isError) return <Failed title={title} retry={() => void refetch()} />;
  const found = data?.breakdowns.find((b) => b.key === breakdown);
  if (!found) return <LoadingCard />;
  return <BreakdownCard breakdown={{ ...found, title }} bars={AREAS[area].bars?.[breakdown]} currency={currency} open={(row) => open(area, row.label, { figure: breakdown, key: row.key })} />;
}

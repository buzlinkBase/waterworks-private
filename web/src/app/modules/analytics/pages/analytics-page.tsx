import { DownloadOutlined, ReloadOutlined } from "@ant-design/icons";
import { Alert, Select } from "antd";
import { useLocation, useNavigate, useSearch } from "@tanstack/react-router";
import dayjs from "dayjs";
import { Button } from "@onepunch/ui/components/button/button";
import { MobileRangePicker } from "@onepunch/ui/components/mobile-range-picker";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { useZones } from "@/app/modules/structure/hooks/use-structure-queries";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate } from "@/shared/utils/format";
import { BreakdownCard, LoadingCard, TrendCard } from "../components/chart-cards";
import { FigureTile } from "../components/figure-tile";
import { RecordsDrawer } from "../components/records-drawer";
import { AREAS, REPORTS_EXPORT, seriesDrill } from "../constants/areas.const";
import { useAnalytics } from "../hooks/use-analytics-queries";
import type { AnalyticsArea, AnalyticsColumn, AnalyticsDrill, AnalyticsFilter } from "../models/analytics.model";
import { downloadAnalytics } from "../utils/analytics-export";
import { DATE, filterFromSearch, formatPeriod, openedFromSearch, type OpenedFigure } from "../utils/analytics-search";

/** The last card of an odd number takes the full row. */
const wide = (index: number, count: number) => (index === count - 1 && index % 2 === 0 ? "xl:col-span-2" : "");

/** The series a chart names, in its order. */
const pick = (all: AnalyticsColumn[], keys: string[]) => keys.flatMap((key) => all.filter((s) => (key.endsWith("*") ? s.key.startsWith(key.slice(0, -1)) : s.key === key)));

/** One Analytics page: headline figures, charts by month and breakdowns. Each figure opens what it is made of. */
export default function AnalyticsPage({ area }: { area: AnalyticsArea }) {
  const config = AREAS[area];
  const currency = useCurrency();
  const navigate = useNavigate();
  const { pathname } = useLocation();
  const search = useSearch({ strict: false }) as Record<string, unknown>;
  const all = filterFromSearch(search);
  const { classificationId, ...unclassified } = all;
  const filter: AnalyticsFilter = !config.hasFilters ? { from: all.from, to: all.to } : config.comparesClassifications ? unclassified : { ...unclassified, ...(classificationId && { classificationId }) };
  const opened = openedFromSearch(search);
  const { data, isFetching, isError, refetch } = useAnalytics(area, filter);
  const { data: zones } = useZones();
  const { data: classifications } = useClassifications();

  // The address holds the filter and the opened figure, so both survive a reload and the Back button.
  const show = (next: AnalyticsFilter, figure: OpenedFigure | null, replace: boolean) =>
    void navigate({ to: pathname, search: { ...next, ...figure } as never, replace });
  const setFilter = (change: Partial<AnalyticsFilter>) => show({ ...filter, ...change }, null, true);
  const opener = (title: string, drill: AnalyticsDrill | null) => (drill ? () => show(filter, { ...drill, title }, false) : undefined);
  const openKpi = (key: string, label: string) => opener(label, config.opens[key] ? { figure: config.opens[key] } : null);
  const openMonth = (month: string, series: AnalyticsColumn) => {
    const drill = seriesDrill(config, series.key);
    return opener(`${series.label}, ${formatPeriod(month)}`, drill && { ...drill, month });
  };

  const charts = config.charts.map((c) => ({ ...c, columns: pick(data?.seriesDefinitions ?? [], c.series) })).filter((c) => c.columns.length > 0);
  const selectProps = { allowClear: true, showSearch: true, optionFilterProp: "label", className: "w-full sm:w-52" } as const;
  const chartGrid = (
    <div className="grid gap-4 xl:grid-cols-2">
      {charts.map((c, i) => <TrendCard key={c.title} title={c.title} kind={c.kind} points={data?.series ?? []} series={c.columns} currency={currency} className={wide(i, charts.length)} open={openMonth} />)}
    </div>
  );
  const breakdownGrid = (
    <div className="grid gap-4 xl:grid-cols-2">
      {data?.breakdowns.map((b, i) => (
        <BreakdownCard key={b.key} breakdown={b} bars={config.bars?.[b.key]} currency={currency} className={wide(i, data.breakdowns.length)}
          open={(row) => opener(row.label, { figure: b.key, key: row.key })} />
      ))}
    </div>
  );
  return (
    <>
      <PageHeader title={config.title} subtitle={config.subtitle} actions={
        <>
          <Button icon={<ReloadOutlined spin={isFetching} />} disabled={isFetching} onClick={() => void refetch()}>Refresh</Button>
          <PermissionGate permission={REPORTS_EXPORT}>
            <Button icon={<DownloadOutlined />} disabled={!data} onClick={() => { if (data) void downloadAnalytics(data, config.title); }}>Export to Excel</Button>
          </PermissionGate>
        </>
      } />
      <div className="mb-3 flex flex-wrap items-start gap-2">
        <MobileRangePicker allowClear={false} value={[dayjs(filter.from), dayjs(filter.to)]} onChange={(v) => { if (v?.[0] && v[1]) setFilter({ from: v[0].format(DATE), to: v[1].format(DATE) }); }} />
        {config.hasFilters && (
          <>
            <Select {...selectProps} aria-label="Zone" placeholder="All zones" value={filter.zoneId} onChange={(v?: string) => setFilter({ zoneId: v })}
              options={(zones ?? []).map((z) => ({ value: z.id, label: `${z.name}, ${z.barangayName}` }))} />
            {!config.comparesClassifications && (
              <Select {...selectProps} aria-label="Classification" placeholder="All classifications" value={filter.classificationId} onChange={(v?: string) => setFilter({ classificationId: v })}
                options={(classifications ?? []).map((c) => ({ value: c.id, label: c.name }))} />
            )}
          </>
        )}
      </div>
      <p className="mb-4 mt-0 text-xs text-(--ant-color-text-secondary)">{config.note}{config.hasFilters && " Consumers count in the zone and classification they are in now."}</p>

      {isError && <Alert type="error" showIcon className="mb-4" message="Couldn't load these figures." action={<a onClick={() => void refetch()}>Retry</a>} />}
      {data && !isFetching && data.from > filter.from && <Alert type="info" showIcon className="mb-4" message={`Only the most recent 24 months are shown, from ${formatDate(data.from)}.`} />}
      {!data && !isError && <div className="grid gap-4 xl:grid-cols-2">{[1, 2, 3, 4].map((i) => <LoadingCard key={i} />)}</div>}
      {data && (
        <div className={`flex flex-col gap-4 transition-opacity ${isFetching ? "opacity-60" : ""}`}>
          <div className="grid grid-cols-[repeat(auto-fit,minmax(160px,1fr))] gap-3">
            {data.kpis.map((k) => <FigureTile key={k.key} kpi={k} direction={config.directions[k.key]} currency={currency} open={openKpi(k.key, k.label)} />)}
          </div>
          {config.breakdownsFirst ? <>{breakdownGrid}{chartGrid}</> : <>{chartGrid}{breakdownGrid}</>}
        </div>
      )}
      <RecordsDrawer area={area} filter={filter} opened={opened} currency={currency} onClose={() => show(filter, null, true)} />
    </>
  );
}

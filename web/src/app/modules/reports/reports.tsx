import { useEffect, useState } from "react";
import { Alert, Card, DatePicker, Select, Table, Tag } from "antd";
import dayjs from "dayjs";
import { useQuery } from "@tanstack/react-query";
import { useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { DownloadOutlined, FilePdfOutlined } from "@ant-design/icons";
import httpClient from "@onepunch/core/http/http-client";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatDateTime, formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { usePeriods } from "@/app/modules/periods/hooks/use-period-queries";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { ReportCellLink, type ReportLink } from "./report-cell-link";
import { findReport, isMaintenanceReport } from "./report-pages.const";
import { narrowedTo, reportSearch, widened, type ReportSearch } from "./report-search";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "reports");

interface Info { key: string; title: string; description: string; needsPeriod: boolean; needsDates: boolean; needsConsumer: boolean }
type Value = string | number | null;
/** `links`: for each row, what its cells open, by the position of the column. */
interface Result { key: string; title: string; subtitle: string; columns: string[]; rows: Value[][]; totals: Value[] | null; links: Record<string, ReportLink>[] | null }

// Columns whose heading says money get the currency; the rest of the numbers stay plain.
const MONEY = /^(Collected|Reversed amount|Amount|Charges|Total due|Balance|Water charge|Surcharges|Maintenance fee|E-VAT|Other surcharges|Discounts and incentives|Early payment discount|Other discounts|Penalty|Current charges|Previous balance|Amount paid|Balance left|Debit|Credit|Advance|Advance left|Add-on charges|Opening float|Cash received|Cash handed back|Expected cash|Counted cash|Over or short|Other channels|Paid on charges|Overdue on bills|Other overdue|Total overdue|Opening balance|Bills posted|Penalties|Other charges|Payments received|Credits|Reversals|Ending balance|Owed|Held in advance)$/;
// Words that are money in the repair reports only: elsewhere they can head a count.
const REPAIR_MONEY = /^(Estimates?|Actual cost|Cost|Average cost|Average cost each|Materials|Labor|Other|Over or under|Cost of the (repeat|work)|Price when bought|Charged|Paid|Unpaid|Already on bills)$/;
const DATE = /^(Date|Disconnected on|Due date|Date paid|Oldest due date)$/;

/** One report, named by the address. The menu lists them all; the month, dates and consumer chosen stay when moving between reports. Names and figures open what they stand for. */
export default function ReportsPage() {
  const currency = useCurrency();
  const { key = "" } = useParams({ strict: false }) as { key?: string };
  const { data: catalog, error: catalogError } = useQuery({ queryKey: ["waterworks", "reports"], queryFn: () => httpClient.getUnwrapped<Info[]>(ENDPOINT) });
  const { data: periods } = usePeriods();
  const navigate = useNavigate();
  const search = reportSearch(useSearch({ strict: false }) as Record<string, unknown>);
  // What was chosen on this page. The menu's links carry nothing, so it fills those in; a link from a figure says all it means.
  const [chosen, setChosen] = useState<ReportSearch>({});
  const info = catalog?.find((c) => c.key === key);

  const params: ReportSearch = { ...search };
  const source = Object.keys(search).length > 0 ? search : chosen;
  const keepOrFill = (needed: boolean | undefined, ...keys: ("periodId" | "from" | "to" | "consumerId")[]) => {
    for (const k of keys) { if (needed && source[k]) params[k] = source[k]; else delete params[k]; }
  };
  keepOrFill(info?.needsPeriod, "periodId");
  keepOrFill(info?.needsDates && !search.sessionId, "from", "to");
  keepOrFill(info?.needsConsumer, "consumerId");
  const { periodId, consumerId } = params;
  const range = params.from && params.to ? [params.from, params.to] as const : null;
  const narrowed = narrowedTo(search);

  const open = (next: ReportSearch, replace: boolean) => void navigate({ to: "/reports/$key", params: { key }, search: next as never, replace });
  const choose = (change: ReportSearch) => {
    setChosen((c) => ({ ...c, ...change }));
    open(reportSearch({ ...params, ...change }), true);
  };
  // The address holds all of it, so Back from a consumer or another report returns to the same figures.
  const address = JSON.stringify(params);
  const complete = Object.keys(params).every((k) => search[k as keyof ReportSearch]);
  useEffect(() => {
    if (!complete) void navigate({ to: "/reports/$key", params: { key }, search: JSON.parse(address) as never, replace: true });
  }, [complete, address, key, navigate]);

  const ready = !!info && (!info.needsPeriod || !!periodId) && (!info.needsConsumer || !!consumerId);
  const { data, isFetching, error } = useQuery({
    queryKey: ["waterworks", "reports", key, params], enabled: ready,
    queryFn: () => httpClient.getUnwrapped<Result>(`${ENDPOINT}/${key}`, { params }),
  });

  const cell = (column: string, v: Value) => {
    if (v === null || v === "") return "";
    if (typeof v === "number" && (MONEY.test(column) || (isMaintenanceReport(key) && REPAIR_MONEY.test(column)))) return formatMoney(v, currency);
    if (typeof v === "string" && DATE.test(column) && /^\d{4}-\d{2}-\d{2}/.test(v)) return formatDate(v);
    if (typeof v === "string" && /^\d{4}-\d{2}-\d{2}$/.test(v)) return formatDate(v);
    if (typeof v === "string" && /^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}/.test(v)) return formatDateTime(v);
    if (typeof v === "number") return v.toLocaleString(undefined, { maximumFractionDigits: 3 });
    return v;
  };
  /** Nothing to open behind an empty cell, or a count of none. */
  const linked = (content: React.ReactNode, v: Value, link?: ReportLink) =>
    !link || v === null || v === "" || (v === 0 && link.kind === "report") ? content : <ReportCellLink link={link}>{content}</ReportCellLink>;
  const qs = new URLSearchParams(params).toString();
  const fileUrl = (format: "xlsx" | "pdf" | "csv") => `${ENDPOINT}/${key}/${format}${qs ? `?${qs}` : ""}`;
  const [openingPdf, setOpeningPdf] = useState(false);
  const openPdf = () => {
    setOpeningPdf(true);
    void openFile(fileUrl("pdf")).finally(() => setOpeningPdf(false));
  };

  return (
    <>
      <PageHeader
        title={info?.title ?? findReport(key)?.label ?? "Report"}
        subtitle={info?.description}
        actions={
          <PermissionGate permission="waterworks:Water Reports:Export">
            <Button icon={<FilePdfOutlined />} disabled={!data} loading={openingPdf} onClick={openPdf}>PDF</Button>
            <Button icon={<DownloadOutlined />} disabled={!data} onClick={() => void openFile(fileUrl("xlsx"), { download: `${key}.xlsx` })}>Export to Excel</Button>
            <Button icon={<DownloadOutlined />} disabled={!data} onClick={() => void openFile(fileUrl("csv"), { download: `${key}.csv` })}>CSV</Button>
          </PermissionGate>
        }
      />
      <Card>
        <div className="mb-4 flex flex-wrap items-end gap-4 empty:hidden">
          {info?.needsPeriod && (
            <label className="flex flex-col gap-1">Billing period
              <Select className="w-52" placeholder="Choose the month" value={periodId} onChange={(v: string) => choose({ periodId: v })} options={(periods ?? []).map((p) => ({ value: p.id, label: p.name }))} />
            </label>
          )}
          {info?.needsConsumer && (
            <label className="flex flex-col gap-1">Consumer
              <ConsumerSelect className="w-72" value={consumerId ?? null} onChange={(v) => choose({ consumerId: v ?? undefined })} />
            </label>
          )}
          {info?.needsDates && !search.sessionId && (
            <label className="flex flex-col gap-1">{info.needsConsumer ? "Dates (last 12 months if empty)" : "Dates (this month if empty)"}
              <DatePicker.RangePicker value={range ? [dayjs(range[0]), dayjs(range[1])] : null} onChange={(_, s) => choose(s[0] && s[1] ? { from: s[0], to: s[1] } : { from: undefined, to: undefined })} />
            </label>
          )}
        </div>
        {narrowed.length > 0 && (
          <div className="mb-4 flex flex-wrap items-center gap-2">
            <span>Showing only</span>
            {narrowed.map((word, i) => <Tag key={i} className="m-0">{word}</Tag>)}
            <Button type="link" size="small" onClick={() => open(widened(params), false)}>Show everything</Button>
          </div>
        )}
        {catalog && !info && <Alert type="warning" showIcon message="This report isn't available." />}
        {(error || catalogError) && <Alert className="mb-4" type="error" showIcon message="The report could not be made." />}
        {info?.needsPeriod && !periodId && <Alert type="warning" showIcon message="Choose a billing period to see this report." />}
        {info?.needsConsumer && !consumerId && <Alert type="warning" showIcon message="Choose a consumer to see this report." />}
        {data && (
          <FitTable
            size="small" loading={isFetching} pagination={{ pageSize: 50, hideOnSinglePage: true }} rowKey="key" dataSource={data.rows.map((values, i) => ({ key: i, values, links: data.links?.[i] }))}
            title={() => <strong>{data.title} · {data.subtitle}</strong>}
            columns={data.columns.map((column, i) => ({
              title: column, key: column + i, align: (data.rows.some((row) => typeof row[i] === "number") ? "right" : "left") as "left" | "right",
              render: (_: unknown, row: { values: Value[]; links?: Record<string, ReportLink> }) => linked(cell(column, row.values[i]), row.values[i], row.links?.[i]),
            }))}
            summary={() => data.totals && (
              <Table.Summary.Row>
                {data.totals.map((v, i) => <Table.Summary.Cell key={i} index={i} align={typeof v === "number" ? "right" : "left"}><strong>{cell(data.columns[i], v)}</strong></Table.Summary.Cell>)}
              </Table.Summary.Row>
            )}
          />
        )}
      </Card>
    </>
  );
}

import { useState } from "react";
import { Alert, Card, DatePicker, Select, Table } from "antd";
import { useQuery } from "@tanstack/react-query";
import { DownloadOutlined } from "@ant-design/icons";
import httpClient from "@onepunch/core/http/http-client";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { usePeriods } from "@/app/modules/periods/hooks/use-period-queries";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "reports");

interface Info { key: string; title: string; description: string; needsPeriod: boolean; needsDates: boolean; needsConsumer: boolean }
interface Result { key: string; title: string; subtitle: string; columns: string[]; rows: (string | number | null)[][]; totals: (string | number | null)[] | null }

// Columns whose heading says money get the currency; the rest of the numbers stay plain.
const MONEY = /^(Collected|Reversed amount|Amount|Charges|Total due|Balance|Water charge|Surcharges|Discounts and incentives|Penalty|Current charges|Previous balance|Amount paid|Balance left|Debit|Credit|Advance|Advance left)$/;
const DATE = /^(Date|Disconnected on|Due date|Date paid)$/;

export default function ReportsPage() {
  const currency = useCurrency();
  const { data: catalog } = useQuery({ queryKey: ["waterworks", "reports"], queryFn: () => httpClient.getUnwrapped<Info[]>(ENDPOINT) });
  const { data: periods } = usePeriods();
  const [key, setKey] = useState<string>("reading-progress");
  const [periodId, setPeriodId] = useState<string | undefined>();
  const [consumerId, setConsumerId] = useState<string | null>(null);
  const [range, setRange] = useState<[string, string] | null>(null);
  const info = catalog?.find((c) => c.key === key);

  const params: Record<string, string> = {};
  if (info?.needsPeriod && periodId) params.periodId = periodId;
  if (info?.needsDates && range) { params.from = range[0]; params.to = range[1]; }
  if (info?.needsConsumer && consumerId) params.consumerId = consumerId;
  const ready = !!info && (!info.needsPeriod || !!periodId) && (!info.needsConsumer || !!consumerId);
  const { data, isFetching, error } = useQuery({
    queryKey: ["waterworks", "reports", key, params], enabled: ready,
    queryFn: () => httpClient.getUnwrapped<Result>(`${ENDPOINT}/${key}`, { params }),
  });

  const cell = (column: string, v: string | number | null) => {
    if (v === null || v === "") return "";
    if (typeof v === "number" && MONEY.test(column)) return formatMoney(v, currency);
    if (typeof v === "string" && DATE.test(column) && /^\d{4}-\d{2}-\d{2}/.test(v)) return formatDate(v);
    if (typeof v === "number") return v.toLocaleString(undefined, { maximumFractionDigits: 3 });
    return v;
  };
  const qs = new URLSearchParams(params).toString();

  return (
    <>
      <PageHeader
        title="Reports"
        subtitle="Day-to-day numbers for the month: readings, bills, collections, memos and disconnections."
        actions={
          <PermissionGate permission="waterworks:Water Reports:Export">
            <Button icon={<DownloadOutlined />} disabled={!data} onClick={() => void openFile(`${ENDPOINT}/${key}/xlsx${qs ? `?${qs}` : ""}`, { download: `${key}.xlsx` })}>Export to Excel</Button>
          </PermissionGate>
        }
      />
      <Card>
        <div className="mb-4 flex flex-wrap items-end gap-4">
          <label className="flex flex-col gap-1">Report
            <Select className="w-64" value={key} onChange={setKey} options={(catalog ?? []).map((c) => ({ value: c.key, label: c.title }))} />
          </label>
          {info?.needsPeriod && (
            <label className="flex flex-col gap-1">Billing period
              <Select className="w-52" placeholder="Choose the month" value={periodId} onChange={setPeriodId} options={(periods ?? []).map((p) => ({ value: p.id, label: p.name }))} />
            </label>
          )}
          {info?.needsConsumer && (
            <label className="flex flex-col gap-1">Consumer
              <ConsumerSelect className="w-72" value={consumerId} onChange={setConsumerId} />
            </label>
          )}
          {info?.needsDates && (
            <label className="flex flex-col gap-1">{info.needsConsumer ? "Dates (last 12 months if empty)" : "Dates (this month if empty)"}
              <DatePicker.RangePicker onChange={(_, s) => setRange(s[0] && s[1] ? [s[0], s[1]] : null)} />
            </label>
          )}
        </div>
        {info && <Alert className="mb-4" type="info" showIcon message={info.description} />}
        {error && <Alert className="mb-4" type="error" showIcon message="The report could not be made." />}
        {info?.needsPeriod && !periodId && <Alert type="warning" showIcon message="Choose a billing period to see this report." />}
        {info?.needsConsumer && !consumerId && <Alert type="warning" showIcon message="Choose a consumer to see this report." />}
        {data && (
          <FitTable
            size="small" loading={isFetching} pagination={{ pageSize: 50, hideOnSinglePage: true }} rowKey={(_, i) => String(i)} dataSource={data.rows}
            title={() => <strong>{data.title} · {data.subtitle}</strong>}
            columns={data.columns.map((column, i) => ({
              title: column, key: column + i, align: (data.rows[0]?.[i] !== undefined && typeof data.rows[0][i] === "number" ? "right" : "left") as "left" | "right",
              render: (_: unknown, row: (string | number | null)[]) => cell(column, row[i]),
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

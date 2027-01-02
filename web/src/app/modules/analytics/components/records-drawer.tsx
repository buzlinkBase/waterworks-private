import { Alert, Drawer, Table } from "antd";
import { useNavigate } from "@tanstack/react-router";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { formatDate } from "@/shared/utils/format";
import { RECORD_KIND } from "../constants/areas.const";
import { useAnalyticsRecords } from "../hooks/use-analytics-queries";
import type { AnalyticsArea, AnalyticsFilter, AnalyticsRecord } from "../models/analytics.model";
import { formatValue } from "../utils/analytics-format";
import type { OpenedFigure } from "../utils/analytics-search";

/** Where a record opens: its own page if it has one, its consumer's page, or its list when it is about no consumer. Null when the person may not open it. */
export function recordPath(r: AnalyticsRecord, may: (permission: string) => boolean): string | null {
  const kind = RECORD_KIND[r.kind];
  if (kind?.page) return kind.permission && may(kind.permission) ? kind.page(r.id) : null;
  if (r.consumerId) return may("waterworks:Consumer:View") ? `/consumers/${r.consumerId}` : null;
  return kind?.path && kind.permission && may(kind.permission) ? kind.path : null;
}

interface Props { area: AnalyticsArea; filter: AnalyticsFilter; opened: OpenedFigure | null; currency: string; onClose: () => void }

/** What a figure is made of. Each record opens its page, and Back returns here. */
export function RecordsDrawer({ area, filter, opened, currency, onClose }: Props) {
  const navigate = useNavigate();
  const { data, isLoading, isError, refetch } = useAnalyticsRecords(area, filter, opened && { figure: opened.figure, key: opened.key, month: opened.month });
  const records = data?.records ?? [];
  const unit = data?.unit ?? "Currency";
  const pathOf = (r: AnalyticsRecord) => recordPath(r, (permission) => authStorage.hasAnyPermission(permission));
  const go = (path: string) => void navigate({ href: path });
  const has = (of: (r: AnalyticsRecord) => unknown) => records.some((r) => of(r) !== null);
  return (
    <Drawer open={!!opened} onClose={onClose} title={opened?.title} size={860}>
      {isError ? <Alert type="error" showIcon message="Couldn't load the list." action={<a onClick={() => void refetch()}>Retry</a>} /> : (
        <>
          {data && (
            <div className="mb-3 flex flex-wrap justify-between gap-3">
              <span>{data.total.toLocaleString()} {data.total === 1 ? "record" : "records"}{data.total > records.length && `, the first ${records.length} shown`}</span>
              {data.totalAmount !== null && <span>Total <strong>{formatValue(data.totalAmount, unit, currency)}</strong></span>}
            </div>
          )}
          <Table<AnalyticsRecord> size="small" loading={isLoading} dataSource={records} scroll={{ x: true }} rowKey={(r) => `${r.kind}-${r.id}`}
            pagination={{ pageSize: 20, hideOnSinglePage: true, showSizeChanger: false }}
            onRow={(r) => { const path = pathOf(r); return path ? { onClick: () => go(path), className: "cursor-pointer" } : {}; }}
            columns={[
              {
                title: "Record", dataIndex: "number",
                render: (v: string, r) => {
                  const path = pathOf(r);
                  const text = v || "No number";
                  return <><div>{path ? <a href={path} onClick={(e) => { e.stopPropagation(); if (e.ctrlKey || e.metaKey) return; e.preventDefault(); go(path); }}>{text}</a> : text}</div>
                    <div className="text-xs text-(--ant-color-text-secondary)">{RECORD_KIND[r.kind]?.label}</div></>;
                },
              },
              ...(has((r) => r.date) ? [{ title: "Date", dataIndex: "date", render: formatDate }] : []),
              { title: "Details", dataIndex: "description", render: (v: string, r) => <><div>{v}</div>{r.note && <div className="text-xs text-(--ant-color-text-secondary)">{r.note}</div>}</> },
              ...(has((r) => r.state) ? [{ title: "Status", dataIndex: "state" }] : []),
              ...(has((r) => r.amount) ? [{ title: unit === "Volume" ? "Water" : unit === "Hours" ? "Hours" : "Amount", dataIndex: "amount", align: "right" as const, render: (v: number | null) => <span className="tabular-nums">{formatValue(v, unit, currency)}</span> }] : []),
            ]} />
        </>
      )}
    </Drawer>
  );
}

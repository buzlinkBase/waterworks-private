import { useState, type ReactNode } from "react";
import { Alert, Card, Col, DatePicker, Empty, Row, Skeleton, Table, Tabs } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { KpiTile } from "../components/kpi-tile";
import { BreakdownBar, MonthChart } from "../components/trend-chart";
import { useAnalytics, useAnalyticsDetails } from "../hooks/use-analytics-queries";
import type { BucketItem, CountItem, DelinquentItem, ZoneItem } from "../models/analytics.model";
import { change } from "../utils/change";

const amounts = (items: BucketItem[]) => items.map((i) => ({ name: i.label, value: i.amount }));
const counts = (items: CountItem[]) => items.map((i) => ({ name: i.name, value: i.count }));
const percent = (v: number | null) => (v === null ? "—" : `${v}%`);
const cubic = (v: number) => `${v.toLocaleString(undefined, { maximumFractionDigits: 1 })} m³`;
const whole = (v: number) => v.toLocaleString();

function Panel({ title, extra, wide, children }: { title: string; extra?: ReactNode; wide?: boolean; children: ReactNode }) {
  return <Col xs={24} lg={wide ? 24 : 12}><Card title={title} extra={extra} className="h-full">{children}</Card></Col>;
}

export default function AnalyticsPage() {
  const currency = useCurrency();
  // The last twelve months until the person picks other months.
  const [range, setRange] = useState<[Dayjs, Dayjs] | null>(null);
  const [tab, setTab] = useState("overview");
  const from = range?.[0].startOf("month").format("YYYY-MM-DD");
  const to = range?.[1].endOf("month").format("YYYY-MM-DD");
  const { data, isLoading, error } = useAnalytics(from, to);
  const { data: more, error: moreError } = useAnalyticsDetails(from, to, tab !== "overview");
  const money = (n: number) => formatMoney(n, currency);
  const failed = (error ?? moreError) as Error | null;
  const before = data?.previous;
  const versus = (now: number, then: number | undefined, fallback: string) => (then === undefined ? fallback : (change(now, then) ?? fallback));
  const waiting = moreError ? null : <Skeleton active />;

  return (
    <>
      <PageHeader
        title="Analytics"
        subtitle="How billing, collections, water use and service are moving, month by month."
        actions={
          <DatePicker.RangePicker
            picker="month" allowClear value={range} disabledDate={(d) => d.isAfter(dayjs(), "month")}
            onChange={(v) => setRange(v && v[0] && v[1] ? [v[0], v[1]] : null)}
          />
        }
      />
      {failed && <Alert className="mb-4!" type="error" showIcon message={failed.message || "The figures could not be loaded."} />}
      {isLoading || !data ? (
        <Skeleton active />
      ) : (
        <div className="flex flex-col gap-4">
          <Row gutter={[16, 16]}>
            <Col xs={12} lg={6}><KpiTile title="Billed" value={money(data.billed)} hint={versus(data.billed, before?.billed, "Posted and released bills")} /></Col>
            <Col xs={12} lg={6}><KpiTile title="Collected" value={money(data.collected)} hint={versus(data.collected, before?.collected, "Payments received, not reversed")} /></Col>
            <Col xs={12} lg={6}><KpiTile title="Collection efficiency" value={percent(data.efficiency)} hint={before && before.efficiency !== null ? `Collected ÷ billed. It was ${before.efficiency}%` : "Collected ÷ billed"} /></Col>
            <Col xs={12} lg={6}><KpiTile title="Water billed" value={cubic(data.consumption)} hint={versus(data.consumption, before?.consumption, "On posted and released bills")} /></Col>
          </Row>
          {before && <div className="text-xs opacity-65">Compared with {formatDate(before.from)} to {formatDate(before.to)}.</div>}
          <Tabs activeKey={tab} onChange={setTab} items={[
            {
              key: "overview", label: "Overview", children: (
                <Row gutter={[16, 16]}>
                  <Col xs={12} lg={6}><KpiTile title="Bills" value={whole(data.billCount)} hint="Posted and released in the months" /></Col>
                  <Col xs={12} lg={6}><KpiTile title="Average bill" value={money(data.averageBill)} hint="Current charges per bill" /></Col>
                  <Col xs={12} lg={6}><KpiTile title="Average use" value={cubic(data.averageUse)} hint="Per bill" /></Col>
                  <Col xs={12} lg={6}><KpiTile title="Consumers who paid" value={whole(data.payers)} hint={`${whole(data.paymentCount)} payments, ${money(data.averagePayment)} on average`} /></Col>
                  <Panel wide title="Billed and collected">
                    <MonthChart data={data.months} format={money} empty="No bills or payments in these months yet." series={[{ key: "billed", name: "Billed", muted: true }, { key: "collected", name: "Collected" }]} />
                  </Panel>
                  <Panel title="Revenue by classification"><BreakdownBar items={data.byClassification.map((i) => ({ name: i.name, value: i.amount }))} /></Panel>
                  <Panel title="Revenue by zone"><BreakdownBar items={data.byZone.map((i) => ({ name: i.name, value: i.amount }))} /></Panel>
                </Row>
              ),
            },
            {
              key: "collection", label: "Collection", children: !more ? waiting : (
                <Row gutter={[16, 16]}>
                  <Panel title="Collection efficiency">
                    <MonthChart line percent data={data.months} format={(v) => `${v}%`} empty="Nothing was billed in these months." series={[{ key: "efficiency", name: "Collected ÷ billed" }]} />
                  </Panel>
                  <Panel title="Bills paid on time" extra={more.billsDue > 0 && <span>{whole(more.billsOnTime)} of {whole(more.billsDue)} ({percent(more.onTimePercent)})</span>}>
                    <MonthChart line percent data={more.onTime} format={(v) => `${v}%`} empty="No bill was paid by its due date in these months." series={[{ key: "percent", name: "Fully paid by the due date" }]} />
                  </Panel>
                  <Panel title="Collections by channel"><BreakdownBar items={data.byChannel.map((i) => ({ name: i.name, value: i.amount }))} /></Panel>
                  <Panel title="What the bills are made of" extra={more.discountsGiven > 0 && <span>less {money(more.discountsGiven)} in discounts</span>}><BreakdownBar items={amounts(more.makeup)} /></Panel>
                  <Panel title="Arrears by age, today" extra={<span>{money(data.arrearsTotal)} owed</span>}><BreakdownBar items={amounts(data.arrears)} /></Panel>
                  <Panel title="Arrears by route, today" extra={more.arrearsByRoute.length > 8 && <span>8 highest of {more.arrearsByRoute.length}</span>}><BreakdownBar items={amounts(more.arrearsByRoute)} /></Panel>
                  <Panel wide title="Zones side by side">
                    <FitTable<ZoneItem>
                      size="small" rowKey="zoneId" pagination={{ pageSize: 20, hideOnSinglePage: true }} dataSource={more.zones}
                      columns={[
                        { title: "Zone", key: "z", render: (_, z) => `${z.zone}, ${z.barangay}`, sorter: (a, b) => `${a.zone}, ${a.barangay}`.localeCompare(`${b.zone}, ${b.barangay}`) },
                        { title: "Active consumers", dataIndex: "active", align: "right", render: whole, sorter: (a, b) => a.active - b.active },
                        { title: "Water billed", dataIndex: "consumption", align: "right", render: cubic, sorter: (a, b) => a.consumption - b.consumption },
                        { title: "Billed", dataIndex: "billed", align: "right", render: money, sorter: (a, b) => a.billed - b.billed },
                        { title: "Collected", dataIndex: "collected", align: "right", render: money, sorter: (a, b) => a.collected - b.collected },
                        { title: "Efficiency", dataIndex: "efficiency", align: "right", render: percent, sorter: (a, b) => (a.efficiency ?? -1) - (b.efficiency ?? -1) },
                        { title: "Owed today", dataIndex: "owed", align: "right", render: money, sorter: (a, b) => a.owed - b.owed },
                      ]}
                    />
                  </Panel>
                  <Panel wide title="Largest balances, today">
                    <Table<DelinquentItem>
                      size="small" rowKey="consumerId" pagination={false} dataSource={data.topDelinquent}
                      columns={[
                        { title: "Account", dataIndex: "accountNo" },
                        { title: "Consumer", dataIndex: "name" },
                        { title: "Route", dataIndex: "route", responsive: ["md"] },
                        { title: "Owes", dataIndex: "total", align: "right", render: money },
                        { title: "Oldest bucket", dataIndex: "oldest", align: "right", responsive: ["md"], render: (v: number) => (v > 0 ? money(v) : "") },
                      ]}
                    />
                  </Panel>
                </Row>
              ),
            },
            {
              key: "water", label: "Water and readings", children: !more ? waiting : (
                <Row gutter={[16, 16]}>
                  <Panel title="Water billed"><MonthChart data={data.months} format={cubic} empty="No water was billed in these months." series={[{ key: "consumption", name: "Water billed" }]} /></Panel>
                  <Panel title="Meters read">
                    <MonthChart line percent data={more.readings} format={(v) => `${v}%`} empty="No readings in these months." series={[{ key: "percent", name: "Of the meters visited" }]} />
                  </Panel>
                  <Panel title="Water use by zone"><BreakdownBar money={false} unit="m³" items={[...data.byZone].sort((a, b) => b.consumption - a.consumption).map((i) => ({ name: i.name, value: i.consumption }))} /></Panel>
                  <Panel title="Metered bills by water used">{more.useBands.every((b) => b.count === 0) ? <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="Nothing yet." /> : <BreakdownBar money={false} unit="bills" label="Bills" items={counts(more.useBands)} />}</Panel>
                  <Panel title="Why meters were not read"><BreakdownBar money={false} unit="meters" label="Not read" items={counts(more.unreadReasons)} /></Panel>
                  <Panel title="Readings that needed a second look"><BreakdownBar money={false} unit="readings" label="Readings" items={counts(more.readingFlags)} /></Panel>
                </Row>
              ),
            },
            {
              key: "service", label: "Service", children: !more ? waiting : (
                <Row gutter={[16, 16]}>
                  <Panel title="Disconnected and reconnected">
                    <MonthChart data={more.service} format={whole} empty="Nobody was cut or reconnected in these months." series={[{ key: "disconnected", name: "Disconnected", muted: true }, { key: "reconnected", name: "Reconnected" }]} />
                  </Panel>
                  <Panel title="New connections"><MonthChart data={more.service} format={whole} empty="No new connection was activated in these months." series={[{ key: "newConnections", name: "New connections" }]} /></Panel>
                  <Panel title="Consumers by status, today">
                    <BreakdownBar money={false} unit="consumers" label="Consumers" items={[
                      { name: "Active", value: data.consumers.active }, { name: "Disconnected", value: data.consumers.disconnected },
                      { name: "Closed", value: data.consumers.closed }, { name: "Applicants", value: data.consumers.applicants },
                    ]} />
                  </Panel>
                </Row>
              ),
            },
          ]} />
        </div>
      )}
    </>
  );
}

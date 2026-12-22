import { useState } from "react";
import { Alert, Card, Col, DatePicker, Row, Skeleton, Table } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { KpiTile } from "../components/kpi-tile";
import { BreakdownBar, TrendChart } from "../components/trend-chart";
import { useAnalytics } from "../hooks/use-analytics-queries";
import type { DelinquentItem } from "../models/analytics.model";

export default function AnalyticsPage() {
  const currency = useCurrency();
  // The last twelve months until the person picks other months.
  const [range, setRange] = useState<[Dayjs, Dayjs] | null>(null);
  const from = range?.[0].startOf("month").format("YYYY-MM-DD");
  const to = range?.[1].endOf("month").format("YYYY-MM-DD");
  const { data, isLoading, error } = useAnalytics(from, to);
  const money = (n: number) => formatMoney(n, currency);

  return (
    <>
      <PageHeader
        title="Analytics"
        subtitle="How billing, collections and arrears are moving, month by month."
        actions={
          <DatePicker.RangePicker
            picker="month" allowClear value={range} disabledDate={(d) => d.isAfter(dayjs(), "month")}
            onChange={(v) => setRange(v && v[0] && v[1] ? [v[0], v[1]] : null)}
          />
        }
      />
      {error && <Alert className="mb-4" type="error" showIcon message={(error as Error).message || "The figures could not be loaded."} />}
      {isLoading || !data ? (
        <Skeleton active />
      ) : (
        <div className="flex flex-col gap-4">
          <Row gutter={[16, 16]}>
            <Col xs={12} lg={6}><KpiTile title="Billed" value={money(data.billed)} hint="Posted and released bills" /></Col>
            <Col xs={12} lg={6}><KpiTile title="Collected" value={money(data.collected)} hint="Payments received, not reversed" /></Col>
            <Col xs={12} lg={6}><KpiTile title="Collection efficiency" value={data.efficiency === null ? "—" : `${data.efficiency}%`} hint="Collected ÷ billed" /></Col>
            <Col xs={12} lg={6}><KpiTile title="Water billed" value={`${data.consumption.toLocaleString(undefined, { maximumFractionDigits: 1 })} m³`} /></Col>
          </Row>
          <Row gutter={[16, 16]}>
            <Col xs={12} lg={6}><KpiTile title="Bills" value={data.billCount.toLocaleString()} hint="Posted and released in the months" /></Col>
            <Col xs={12} lg={6}><KpiTile title="Average bill" value={money(data.averageBill)} hint="Current charges per bill" /></Col>
            <Col xs={12} lg={6}><KpiTile title="Average use" value={`${data.averageUse.toLocaleString(undefined, { maximumFractionDigits: 1 })} m³`} hint="Per bill" /></Col>
            <Col xs={12} lg={6}><KpiTile title="Consumers who paid" value={data.payers.toLocaleString()} hint={`${data.paymentCount.toLocaleString()} payments, ${money(data.averagePayment)} on average`} /></Col>
          </Row>
          <Card title="Billed and collected">
            <TrendChart months={data.months} />
          </Card>
          <Row gutter={[16, 16]}>
            <Col xs={24} lg={12}>
              <Card title="Revenue by classification"><BreakdownBar items={data.byClassification.map((i) => ({ name: i.name, value: i.amount }))} /></Card>
            </Col>
            <Col xs={24} lg={12}>
              <Card title="Revenue by zone"><BreakdownBar items={data.byZone.map((i) => ({ name: i.name, value: i.amount }))} /></Card>
            </Col>
            <Col xs={24} lg={12}>
              <Card title="Water use by zone"><BreakdownBar money={false} unit="m³" items={[...data.byZone].sort((a, b) => b.consumption - a.consumption).map((i) => ({ name: i.name, value: i.consumption }))} /></Card>
            </Col>
            <Col xs={24} lg={12}>
              <Card title="Consumers by status">
                <BreakdownBar money={false} unit="" items={[
                  { name: "Active", value: data.consumers.active }, { name: "Disconnected", value: data.consumers.disconnected },
                  { name: "Closed", value: data.consumers.closed }, { name: "Applicants", value: data.consumers.applicants },
                ]} />
              </Card>
            </Col>
            <Col xs={24} lg={12}>
              <Card title="Collections by channel"><BreakdownBar items={data.byChannel.map((i) => ({ name: i.name, value: i.amount }))} /></Card>
            </Col>
          </Row>
          <Row gutter={[16, 16]}>
            <Col xs={24} lg={10}>
              <Card title="Arrears by age" extra={<span>{money(data.arrearsTotal)} owed</span>}>
                <BreakdownBar items={data.arrears.map((b) => ({ name: b.label, value: b.amount }))} />
              </Card>
            </Col>
            <Col xs={24} lg={14}>
              <Card title="Largest balances">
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
              </Card>
            </Col>
          </Row>
        </div>
      )}
    </>
  );
}

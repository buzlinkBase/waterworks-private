import type { ReactNode } from "react";
import { Alert, Card, Col, Empty, Progress, Row, Skeleton, Table, Typography } from "antd";
import { Link } from "@tanstack/react-router";
import dayjs from "dayjs";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { filterFromSearch } from "@/app/modules/analytics/utils/analytics-search";
import { KpiTile } from "@/app/modules/analytics/components/kpi-tile";
import { useDashboard } from "@/app/modules/analytics/hooks/use-analytics-queries";
import type { RecentPayment } from "@/app/modules/analytics/models/analytics.model";
import { RepairsCard } from "@/app/modules/maintenance/components/repairs-card";
import { ReportCellLink } from "@/app/modules/reports/report-cell-link";
import type { ReportSearch } from "@/app/modules/reports/report-search";
import { AreaBreakdown, AreaTrend } from "../components/area-cards";
import { ConsumersChart } from "../components/consumers-chart";
import { WaitingBars } from "../components/waiting-bars";

/** A figure that opens the report listing what it counts. None, nothing to open. */
function ToReport({ of, report, query, children }: { of: number; report: string; query: ReportSearch; children: ReactNode }) {
  return of === 0 ? <>{children}</> : <ReportCellLink link={{ kind: "report", id: null, report, query }}>{children}</ReportCellLink>;
}

/** A debt that opens who owes it: the list behind the same figure on Receivables analytics. */
function ToDebts({ of, figure, title, children }: { of: number; figure: "owed" | "overdue"; title: string; children: ReactNode }) {
  return of === 0 ? <>{children}</> : <Link to={"/analytics/receivables" as "/home"} search={{ figure, title } as never} className={figure === "overdue" ? "text-inherit! underline" : undefined}>{children}</Link>;
}

/** The report that lists the consumers of each status. */
const CONSUMER_LISTS = {
  active: { report: "consumer-list", query: { status: "Active" } },
  disconnected: { report: "disconnected", query: {} },
  applicants: { report: "consumer-list", query: { status: "Applicant" } },
  closed: { report: "consumer-list", query: { status: "Closed" } },
} satisfies Record<string, { report: string; query: ReportSearch }>;

/** The last 12 months in charts. They ask for the same figures as the Analytics pages do when opened, so those open at once. */
function Charts({ today, children }: { today: string; children: ReactNode }) {
  const currency = useCurrency();
  const filter = filterFromSearch({}, dayjs(today));
  return (
    <>
      <div className="grid gap-4 xl:grid-cols-5">
        <div className="min-w-0 xl:col-span-3"><AreaTrend area="collections" filter={filter} title="Billed and collected" currency={currency} kind="bar" series={["billed", "collected"]} listedOn={{ billed: "billing" }} /></div>
        <div className="min-w-0 xl:col-span-2"><AreaBreakdown area="receivables" filter={filter} title="Owed today, by age of the debt" currency={currency} breakdown="age" /></div>
      </div>
      <div className="grid gap-4 md:grid-cols-2 xl:grid-cols-3">
        <AreaTrend area="water" filter={filter} title="Water billed" currency={currency} kind="bar" series={["use"]} />
        <AreaTrend area="collections" filter={filter} title="Collected by channel" currency={currency} kind="stacked" series={["channel:*"]} />
        <div className="min-w-0 md:col-span-2 xl:col-span-1">{children}</div>
      </div>
    </>
  );
}

/** Today at a glance: what came in, the last 12 months in charts, how the month's work is going, and what waits on someone. Each figure opens what it is made of. */
export default function DashboardPage() {
  const currency = useCurrency();
  const { data, isLoading, isError } = useDashboard();
  const money = (n: number) => formatMoney(n, currency);

  return (
    <>
      <PageHeader title="Dashboard" subtitle="Today's work, the last 12 months, and where this month stands." />
      {isLoading ? (
        <Skeleton active />
      ) : isError || !data ? (
        <Alert type="error" showIcon message="The dashboard could not be loaded." />
      ) : (
        <div className="flex flex-col gap-4">
          <Row gutter={[16, 16]}>
            <Col xs={12} lg={6}><KpiTile title="Collected today" value={money(data.collectedToday)} link={(v) => <ToReport of={data.paymentsToday} report="payments" query={{ from: data.today, to: data.today, status: "Posted" }}>{v}</ToReport>}
              hint={`${data.paymentsToday} payment${data.paymentsToday === 1 ? "" : "s"}`} /></Col>
            <Col xs={12} lg={6}><KpiTile title="Collected this month" value={money(data.collectedMonth)} link={(v) => <ToReport of={data.collectedMonth} report="payments" query={{ from: `${data.today.slice(0, 7)}-01`, to: data.today, status: "Posted" }}>{v}</ToReport>} /></Col>
            <Col xs={12} lg={6}><KpiTile title="Overdue" value={money(data.overdue)} warn={data.overdue > 0} link={(v) => <ToDebts of={data.overdue} figure="overdue" title="Overdue">{v}</ToDebts>}
              hint={<><ToDebts of={data.outstanding} figure="owed" title="Owed">{money(data.outstanding)}</ToDebts> unpaid in all</>} /></Col>
            <Col xs={12} lg={6}><KpiTile title="Active consumers" value={data.consumers.active} link={(v) => <ToReport of={data.consumers.active} report="consumer-list" query={{ status: "Active" }}>{v}</ToReport>}
              hint={<>
                <ToReport of={data.consumers.disconnected} report="disconnected" query={{}}>{data.consumers.disconnected} disconnected</ToReport> · <ToReport of={data.consumers.applicants} report="consumer-list" query={{ status: "Applicant" }}>{data.consumers.applicants} applicants</ToReport>
              </>} /></Col>
          </Row>
          <Charts today={data.today}>
            <ConsumersChart counts={data.consumers} link={(state, v) => <ToReport of={data.consumers[state]} {...CONSUMER_LISTS[state]}>{v}</ToReport>} />
          </Charts>
          <Row gutter={[16, 16]}>
            <Col xs={24} lg={14}>
              <Card title={data.period ? `Reading progress · ${data.period.name}` : "This month"} extra={data.period && <PermissionGate permission="waterworks:Reading:View"><Link to="/readings/review">Review readings</Link></PermissionGate>}>
                {data.period ? (
                  <div className="flex flex-col items-center gap-6 md:flex-row">
                    <div className="w-52 shrink-0 text-center">
                      <Progress type="dashboard" size={168} strokeWidth={10} percent={data.period.readPercent} format={(p) => <span className="text-3xl font-semibold">{p}%</span>} />
                      <Typography.Paragraph type="secondary" className="mb-0!">
                        <ToReport of={data.period.metered} report="reading-progress" query={{ periodId: data.period.id }}>{data.period.read} of {data.period.metered} meters read</ToReport>
                        {" · "}<ToReport of={data.period.draftBills} report="proof-list" query={{ periodId: data.period.id, status: "Draft" }}>{data.period.draftBills} draft</ToReport>
                        {" and "}<ToReport of={data.period.postedBills} report="proof-list" query={{ periodId: data.period.id, status: "Posted" }}>{data.period.postedBills} posted bills</ToReport>
                      </Typography.Paragraph>
                    </div>
                    <div className="flex max-h-64 w-full min-w-0 flex-1 flex-col gap-2 overflow-y-auto">
                      {data.period.zones.map((z) => (
                        <div key={z.name}>
                          <div className="flex items-baseline gap-3 text-xs">
                            <span className="min-w-0 truncate">{z.name}</span>
                            <span className="ml-auto shrink-0 tabular-nums text-(--ant-color-text-secondary)">{z.read}/{z.metered}</span>
                            {z.read < z.metered && <span className="shrink-0"><ToReport of={z.metered - z.read} report="unread-meters" query={{ periodId: data.period!.id, zone: z.name, status: "Not read yet" }}>{z.metered - z.read} unread</ToReport></span>}
                          </div>
                          <Progress className="m-0! block!" size={["100%", 10]} percent={z.metered === 0 ? 0 : Math.round((100 * z.read) / z.metered)} showInfo={false} />
                        </div>
                      ))}
                    </div>
                  </div>
                ) : (
                  <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={<>No open billing period. <Link to="/periods">Create one</Link>.</>} />
                )}
              </Card>
            </Col>
            <Col xs={24} lg={10}>
              <Card title="Waiting for someone" className="h-full">
                <WaitingBars items={[
                  { label: "Approvals in progress", count: data.pendingApprovals, to: "/approvals/inbox" },
                  { label: "Memos pending", count: data.pendingMemos, to: "/adjustments", search: { status: "Pending" } },
                  { label: "Bill disputes open", count: data.openDisputes, to: "/disputes" },
                ]} />
              </Card>
            </Col>
          </Row>
          <RepairsCard />
          <Card title="Latest payments" extra={<Link to="/cashiering/payments">All payments</Link>}>
            <Table<RecentPayment>
              size="small" rowKey="id" pagination={false} dataSource={data.recentPayments} locale={{ emptyText: "No payments yet." }}
              columns={[
                { title: "Receipt", dataIndex: "receiptNumber", render: (v: string, p) => <ReportCellLink link={{ kind: "receipt", id: p.id, report: null, query: null }}>{v}</ReportCellLink> },
                { title: "Consumer", dataIndex: "consumer", render: (v: string, p) => <ReportCellLink link={{ kind: "consumer", id: p.consumerId, report: null, query: null }}>{v}</ReportCellLink> },
                { title: "Channel", dataIndex: "channel", responsive: ["md"] },
                { title: "Date", dataIndex: "date", responsive: ["md"], render: formatDate },
                { title: "Amount", dataIndex: "amount", align: "right", render: money },
              ]}
            />
          </Card>
        </div>
      )}
    </>
  );
}

import type { ReactNode } from "react";
import { Alert, Card, Col, Empty, Progress, Row, Skeleton, Table, Typography } from "antd";
import { Link } from "@tanstack/react-router";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { KpiTile } from "@/app/modules/analytics/components/kpi-tile";
import { useDashboard } from "@/app/modules/analytics/hooks/use-analytics-queries";
import type { RecentPayment } from "@/app/modules/analytics/models/analytics.model";
import { RepairsCard } from "@/app/modules/maintenance/components/repairs-card";
import { ReportCellLink } from "@/app/modules/reports/report-cell-link";
import type { ReportSearch } from "@/app/modules/reports/report-search";

/** A figure that opens the report listing what it counts. None, nothing to open. */
function ToReport({ of, report, query, children }: { of: number; report: string; query: ReportSearch; children: ReactNode }) {
  return of === 0 ? <>{children}</> : <ReportCellLink link={{ kind: "report", id: null, report, query }}>{children}</ReportCellLink>;
}

/** A debt that opens who owes it: the list behind the same figure on Receivables analytics. */
function ToDebts({ of, figure, title, children }: { of: number; figure: "owed" | "overdue"; title: string; children: ReactNode }) {
  return of === 0 ? <>{children}</> : <Link to={"/analytics/receivables" as "/home"} search={{ figure, title } as never} className={figure === "overdue" ? "text-inherit! underline" : undefined}>{children}</Link>;
}

/** Today at a glance: what came in, how the month's work is going, and what waits on someone. Each figure opens what it is made of. Trends live on the Analytics page. */
export default function DashboardPage() {
  const currency = useCurrency();
  const { data, isLoading, isError } = useDashboard();
  const money = (n: number) => formatMoney(n, currency);

  return (
    <>
      <PageHeader title="Dashboard" subtitle="Today's work and where the month stands." />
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
          <Row gutter={[16, 16]}>
            <Col xs={24} lg={14}>
              <Card title={data.period ? `Reading progress · ${data.period.name}` : "This month"} extra={data.period && <PermissionGate permission="waterworks:Reading:View"><Link to="/readings/review">Review readings</Link></PermissionGate>}>
                {data.period ? (
                  <>
                    <Progress percent={data.period.readPercent} />
                    <Typography.Paragraph type="secondary">
                      <ToReport of={data.period.metered} report="reading-progress" query={{ periodId: data.period.id }}>{data.period.read} of {data.period.metered} meters read</ToReport>
                      {" · "}<ToReport of={data.period.draftBills} report="proof-list" query={{ periodId: data.period.id, status: "Draft" }}>{data.period.draftBills} draft</ToReport>
                      {" and "}<ToReport of={data.period.postedBills} report="proof-list" query={{ periodId: data.period.id, status: "Posted" }}>{data.period.postedBills} posted bills</ToReport>
                    </Typography.Paragraph>
                    <div className="flex flex-col gap-2">
                      {data.period.zones.map((z) => (
                        <div key={z.name} className="flex items-center gap-3">
                          <span className="w-32 shrink-0 truncate">{z.name}</span>
                          <Progress className="m-0 flex-1" size="small" percent={z.metered === 0 ? 0 : Math.round((100 * z.read) / z.metered)} format={() => `${z.read}/${z.metered}`} />
                          <span className="w-20 shrink-0 text-right">
                            {z.read < z.metered && <ToReport of={z.metered - z.read} report="unread-meters" query={{ periodId: data.period!.id, zone: z.name, status: "Not read yet" }}>{z.metered - z.read} unread</ToReport>}
                          </span>
                        </div>
                      ))}
                    </div>
                  </>
                ) : (
                  <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={<>No open billing period. <Link to="/periods">Create one</Link>.</>} />
                )}
              </Card>
            </Col>
            <Col xs={24} lg={10}>
              <Card title="Waiting for someone">
                <ul className="m-0 flex list-none flex-col gap-2 p-0">
                  <li><Link to="/approvals/inbox">{data.pendingApprovals} approvals in progress</Link></li>
                  <li><Link to="/adjustments" search={{ status: "Pending" } as never}>{data.pendingMemos} memos pending</Link></li>
                  <li><Link to="/disputes">{data.openDisputes} bill disputes open</Link></li>
                </ul>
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

import { Alert, Card, Col, Empty, Progress, Row, Skeleton, Table, Typography } from "antd";
import { Link } from "@tanstack/react-router";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { KpiTile } from "@/app/modules/analytics/components/kpi-tile";
import { useDashboard } from "@/app/modules/analytics/hooks/use-analytics-queries";
import type { RecentPayment } from "@/app/modules/analytics/models/analytics.model";

/** Today at a glance: what came in, how the month's work is going, and what waits on someone. Trends live on the Analytics page. */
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
            <Col xs={12} lg={6}><KpiTile title="Collected today" value={money(data.collectedToday)} hint={`${data.paymentsToday} payment${data.paymentsToday === 1 ? "" : "s"}`} /></Col>
            <Col xs={12} lg={6}><KpiTile title="Collected this month" value={money(data.collectedMonth)} /></Col>
            <Col xs={12} lg={6}><KpiTile title="Overdue" value={money(data.overdue)} warn={data.overdue > 0} hint={`${money(data.outstanding)} unpaid in all`} /></Col>
            <Col xs={12} lg={6}><KpiTile title="Active consumers" value={data.consumers.active} hint={`${data.consumers.disconnected} disconnected · ${data.consumers.applicants} applicants`} /></Col>
          </Row>
          <Row gutter={[16, 16]}>
            <Col xs={24} lg={14}>
              <Card title={data.period ? `Reading progress · ${data.period.name}` : "This month"} extra={data.period && <PermissionGate permission="waterworks:Reading:View"><Link to="/readings/review">Review readings</Link></PermissionGate>}>
                {data.period ? (
                  <>
                    <Progress percent={data.period.readPercent} />
                    <Typography.Paragraph type="secondary">
                      {data.period.read} of {data.period.metered} meters read · {data.period.draftBills} draft and {data.period.postedBills} posted bills
                    </Typography.Paragraph>
                    <div className="flex flex-col gap-2">
                      {data.period.zones.map((z) => (
                        <div key={z.name} className="flex items-center gap-3">
                          <span className="w-32 shrink-0 truncate">{z.name}</span>
                          <Progress className="m-0 flex-1" size="small" percent={z.metered === 0 ? 0 : Math.round((100 * z.read) / z.metered)} format={() => `${z.read}/${z.metered}`} />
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
                  <li><Link to="/adjustments">{data.pendingMemos} memos pending</Link></li>
                  <li><Link to="/disputes">{data.openDisputes} bill disputes open</Link></li>
                </ul>
              </Card>
            </Col>
          </Row>
          <Card title="Latest payments" extra={<Link to="/cashiering/payments">All payments</Link>}>
            <Table<RecentPayment>
              size="small" rowKey="receiptNumber" pagination={false} dataSource={data.recentPayments} locale={{ emptyText: "No payments yet." }}
              columns={[
                { title: "Receipt", dataIndex: "receiptNumber" },
                { title: "Consumer", dataIndex: "consumer" },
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

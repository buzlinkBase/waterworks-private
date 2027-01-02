import { useState } from "react";
import { Alert, Card, Col, Descriptions, Row, Spin, Statistic, Table, Tag, Typography } from "antd";
import { AlertOutlined, DisconnectOutlined, DownloadOutlined, EditOutlined, EnvironmentOutlined, PlusOutlined, StopOutlined } from "@ant-design/icons";
import { useNavigate, useParams } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { ServiceCard } from "@/app/modules/disconnections/components/service-card";
import { ConnectionsCard } from "../components/connections-card";
import { ConsumerChargesCard } from "../components/consumer-charges-card";
import { ConsumerProblemsCard } from "@/app/modules/maintenance/components/consumer-problems-card";
import { ReportProblemModal } from "@/app/modules/maintenance/components/report-problem-modal";
import { REQUEST_CREATE } from "@/app/modules/maintenance/constants/permission.const";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney, formatReading } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { exportApi } from "@/app/modules/exports/export.api";
import { STATUS_LABEL as TRANSFER_STATUS } from "@/app/modules/transfers/constants/label.const";
import type { TransferStatus } from "@/app/modules/transfers/models/transfer.model";
import { STATE_COLOR } from "../constants/label.const";
import { useClosure, useConsumer, useConsumerActivity } from "../hooks/use-consumer-queries";
import type { LedgerLine, MeterHistoryItem } from "../models/consumer.model";
import { CloseAccountModal } from "../components/close-account-modal";
import { AssignMeterModal } from "../components/assign-meter-modal";
import { CorrectInstallationModal } from "../components/correct-installation-modal";
import { OpeningBalanceModal } from "../components/opening-balance-modal";
import { RemoveMeterModal } from "../components/remove-meter-modal";

export default function ConsumerDetail() {
  const { id } = useParams({ strict: false }) as { id: string };
  const navigate = useNavigate();
  const currency = useCurrency();
  const { data: consumer, isLoading, isError } = useConsumer(id);
  const [assigning, setAssigning] = useState(false);
  const [removing, setRemoving] = useState<MeterHistoryItem | null>(null);
  const [correcting, setCorrecting] = useState<MeterHistoryItem | null>(null);
  const [balancing, setBalancing] = useState(false);
  const [closing, setClosing] = useState(false);
  const [reporting, setReporting] = useState(false);
  const canOpenTransfers = useHasPermission("waterworks:Service Application:View");
  const canMove = useHasPermission("waterworks:Service Application:Create") && canOpenTransfers;
  const { data: activity } = useConsumerActivity(id);
  const { data: closure } = useClosure(id, consumer?.state === "Closed");

  if (isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  if (isError || !consumer) return <Alert type="error" showIcon message="This consumer could not be loaded." />;

  const current = consumer.meters.find((m) => m.toDate === null);
  const money = (v: number) => (v === 0 ? "" : formatMoney(v, currency));

  return (
    <>
      <PageHeader
        title={consumer.name}
        subtitle={<>Account {consumer.accountNo} <Tag color={STATE_COLOR[consumer.state]} className="ml-2">{consumer.state}</Tag></>}
        actions={
          <>
            <PermissionGate permission="waterworks:Ledger:Export">
              <Button icon={<DownloadOutlined />} onClick={() => void openFile(exportApi.ledger(consumer.id), { download: `ledger-${consumer.accountNo}.xlsx` })}>Export ledger</Button>
            </PermissionGate>
            {(consumer.state === "Active" || consumer.state === "Disconnected") && (
              <PermissionGate permission={REQUEST_CREATE}>
                <Button icon={<AlertOutlined />} onClick={() => setReporting(true)}>Report a problem</Button>
              </PermissionGate>
            )}
            {(consumer.state === "Active" || consumer.state === "Disconnected") && canMove && (
              <Button icon={<EnvironmentOutlined />} onClick={() => void navigate({ to: "/transfers", search: { consumer: consumer.id } } as never)}>Move the connection</Button>
            )}
            {(consumer.state === "Active" || consumer.state === "Disconnected") && (
              <PermissionGate permission="waterworks:Consumer:Close">
                <Button danger icon={<StopOutlined />} onClick={() => setClosing(true)}>Close account</Button>
              </PermissionGate>
            )}
            <PermissionGate permission="waterworks:Consumer:Edit">
              <Button icon={<EditOutlined />} onClick={() => navigate({ to: "/consumers/$id/edit", params: { id: consumer.id } })}>Edit</Button>
            </PermissionGate>
          </>
        }
      />

      {consumer.state === "Closed" && closure && (
        <Alert
          className="mb-4" type="info" showIcon
          message={`Closed on ${formatDate(closure.closedOn)} by ${closure.closedBy}`}
          description={`${closure.reason}. Deposit held ${formatMoney(closure.depositHeld, currency)}, applied ${formatMoney(closure.depositApplied, currency)}, refunded ${formatMoney(closure.depositRefunded, currency)}.`}
        />
      )}
      {consumer.state === "Disconnected" && <Alert className="mb-4" type="warning" showIcon message="Service is disconnected. This account is not billed until it is reconnected." />}

      <Row gutter={[16, 16]}>
        <Col xs={24} lg={consumer.balance === null ? 24 : 16}>
          <Card title="Details">
            <Descriptions column={{ xs: 1, md: 2 }} size="small">
              <Descriptions.Item label="Classification">{consumer.classificationName}</Descriptions.Item>
              <Descriptions.Item label="Address">{consumer.address ?? "—"}</Descriptions.Item>
              <Descriptions.Item label="Barangay">{consumer.barangayName}</Descriptions.Item>
              <Descriptions.Item label="Zone">{consumer.zoneName}</Descriptions.Item>
              <Descriptions.Item label="Route">{consumer.routeName}</Descriptions.Item>
              <Descriptions.Item label="Reading order">{consumer.sequence}</Descriptions.Item>
              <Descriptions.Item label="Contact">{consumer.contactNo ?? "—"}</Descriptions.Item>
              <Descriptions.Item label="Email">{consumer.email ?? "—"}{consumer.noInterruptionEmails && <div className="text-gray-500">No emails about water interruptions</div>}</Descriptions.Item>
              <Descriptions.Item label="Care of">{consumer.careOf ?? "—"}</Descriptions.Item>
              <Descriptions.Item label="Location">
                {consumer.latitude !== null && consumer.longitude !== null ? `${consumer.latitude}, ${consumer.longitude}` : "—"}
              </Descriptions.Item>
              {consumer.flatRateAmount !== null && <Descriptions.Item label="Billing">Flat rate {formatMoney(consumer.flatRateAmount, currency)} a month, no meter reading</Descriptions.Item>}
              {consumer.penaltyExempt && <Descriptions.Item label="Penalty">Exempt from late-payment penalties</Descriptions.Item>}
              {consumer.vatExempt && <Descriptions.Item label="VAT">Exempt from VAT</Descriptions.Item>}
              {consumer.notes && <Descriptions.Item label="Notes" span={2}>{consumer.notes}</Descriptions.Item>}
            </Descriptions>
          </Card>
        </Col>
        {consumer.balance !== null && (
          <Col xs={24} lg={8}>
            <Card>
              <Statistic title="Balance" value={formatMoney(consumer.balance, currency)} />
              <Typography.Text type="secondary">{consumer.balance < 0 ? "In credit" : consumer.balance === 0 ? "Nothing owed" : "Owed"}</Typography.Text>
            </Card>
          </Col>
        )}

        <Col xs={24}><ConnectionsCard consumer={consumer} /></Col>

        <Col xs={24}>
          <Card
            title="Meter"
            extra={
              !current && (
                <PermissionGate permission="waterworks:Meter:Edit">
                  <Button icon={<PlusOutlined />} onClick={() => setAssigning(true)}>Put a meter</Button>
                </PermissionGate>
              )
            }
          >
            <Table<MeterHistoryItem>
              rowKey="assignmentId" size="small" pagination={false} scroll={{ x: "max-content" }} dataSource={consumer.meters}
              locale={{ emptyText: "No meter yet." }}
              columns={[
                { title: "Meter no.", dataIndex: "meterNo" },
                { title: "Brand", dataIndex: "brandName", render: (v: string | null) => v ?? "—" },
                { title: "Size", dataIndex: "size", render: (v: string | null) => v ?? "—" },
                { title: "Installed", dataIndex: "fromDate", render: formatDate },
                { title: "Starting reading", dataIndex: "initialReading", align: "right", render: formatReading },
                { title: "Removed", dataIndex: "toDate", render: (v: string | null) => (v ? formatDate(v) : <Tag color="green">On this consumer</Tag>) },
                { title: "Final reading", dataIndex: "finalReading", align: "right", render: (v: number | null, row) => (row.unreadableReason ? <>{formatReading(v)}<br /><span className="text-gray-500">Not read: {row.unreadableReason}</span></> : formatReading(v)) },
                { title: "Last charge", dataIndex: "lastCharge", align: "right", render: (v: number | null) => (v ? formatMoney(v, currency) : "—") },
                {
                  title: "", key: "actions", width: 96,
                  render: (_, row) => row.toDate === null && (
                    <PermissionGate permission="waterworks:Meter:Edit">
                      <IconAction title="Correct installation" icon={<EditOutlined />} write onClick={() => setCorrecting(row)} />
                      <IconAction title="Take off" icon={<DisconnectOutlined />} write onClick={() => setRemoving(row)} />
                    </PermissionGate>
                  ),
                },
              ]}
            />
          </Card>
        </Col>

        <PermissionGate permission="waterworks:Disconnection:View">
          <Col xs={24}><ServiceCard consumerId={consumer.id} consumerName={consumer.name} state={consumer.state} balance={consumer.balance} /></Col>
        </PermissionGate>

        <Col xs={24}><ConsumerChargesCard consumerId={consumer.id} /></Col>

        {((activity?.requests?.length ?? 0) > 0 || (activity?.jobs?.length ?? 0) > 0) && <Col xs={24}><ConsumerProblemsCard requests={activity!.requests} jobs={activity!.jobs} /></Col>}

        {consumer.ledger !== null && (
          <Col xs={24}>
            <Card
              title="Ledger"
              extra={
                !consumer.ledger.some((l) => l.kind === "Opening") && (
                  <PermissionGate permission="waterworks:Data Import:Run">
                    <Button icon={<PlusOutlined />} onClick={() => setBalancing(true)}>Opening balance</Button>
                  </PermissionGate>
                )
              }
            >
              <Table<LedgerLine>
                rowKey="id" size="small" pagination={{ pageSize: 20, hideOnSinglePage: true }} scroll={{ x: "max-content" }} dataSource={consumer.ledger}
                locale={{ emptyText: "Nothing in the ledger yet. Bills and payments will appear here." }}
                columns={[
                  { title: "Date", dataIndex: "entryDate", width: 130, render: formatDate },
                  { title: "Type", dataIndex: "kind", width: 110, render: (v: string) => (v === "EarlyPayment" ? "Early payment" : v) },
                  { title: "Description", dataIndex: "description" },
                  { title: "Debit", dataIndex: "debit", align: "right", width: 140, render: money },
                  { title: "Credit", dataIndex: "credit", align: "right", width: 140, render: money },
                ]}
              />
            </Card>
          </Col>
        )}

        {activity?.payments && activity.payments.length > 0 && (
          <Col xs={24} lg={12}>
            <Card title="Recent payments">
              <Table size="small" rowKey="id" pagination={false} dataSource={activity.payments} columns={[
                { title: "Date", dataIndex: "date", render: formatDate },
                { title: "Receipt", dataIndex: "receiptNumber" },
                { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
                { title: "Status", dataIndex: "status", render: (v: string) => <Tag>{v}</Tag> },
              ]} />
            </Card>
          </Col>
        )}
        {activity?.memos && activity.memos.length > 0 && (
          <Col xs={24} lg={12}>
            <Card title="Credit and debit memos">
              <Table size="small" rowKey="id" pagination={false} dataSource={activity.memos} columns={[
                { title: "Memo", dataIndex: "memoNumber", render: (v: string | null) => v ?? "Pending" },
                { title: "Type", dataIndex: "kind" },
                { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
                { title: "Status", dataIndex: "status", render: (v: string) => <Tag>{v}</Tag> },
              ]} />
            </Card>
          </Col>
        )}
        {activity?.discounts && activity.discounts.length > 0 && (
          <Col xs={24} lg={12}>
            <Card title="Discounts">
              <Table size="small" rowKey="id" pagination={false} dataSource={activity.discounts} columns={[
                { title: "Discount", dataIndex: "name" },
                { title: "Status", dataIndex: "status", render: (v: string) => <Tag>{v}</Tag> },
                { title: "Valid until", dataIndex: "validTo", render: (v: string | null) => (v ? formatDate(v) : "—") },
              ]} />
            </Card>
          </Col>
        )}
        {((activity?.applications?.length ?? 0) > 0 || (activity?.orders?.length ?? 0) > 0 || (activity?.transfers?.length ?? 0) > 0) && (
          <Col xs={24} lg={12}>
            <Card title="Applications and work orders">
              <Table size="small" rowKey="id" pagination={false}
                dataSource={[
                  ...(activity?.applications ?? []).map((a) => ({ id: a.id, number: a.applicationNumber, type: "Application", status: a.status, createdAt: a.createdAt })),
                  ...(activity?.orders ?? []).map((o) => ({ id: o.id, number: o.orderNumber, type: "Disconnection", status: o.status, createdAt: o.createdAt })),
                  ...(activity?.transfers ?? []).map((t) => ({
                    id: t.id, number: t.transferNumber, type: t.movedOn && t.fromAddress !== t.toAddress ? `Transfer from ${t.fromAddress ?? "no address"}` : "Transfer",
                    status: TRANSFER_STATUS[t.status as TransferStatus] ?? t.status, createdAt: t.movedOn ?? t.createdAt,
                  })),
                ]}
                columns={[
                  { title: "No.", dataIndex: "number" },
                  { title: "Type", dataIndex: "type" },
                  { title: "Status", dataIndex: "status", render: (v: string) => <Tag>{v}</Tag> },
                  { title: "Date", dataIndex: "createdAt", render: formatDate },
                ]} />
            </Card>
          </Col>
        )}
      </Row>

      <ReportProblemModal open={reporting} start={{ consumerId: consumer.id, consumerLabel: `${consumer.accountNo} · ${consumer.name}`, reporterName: consumer.name }} onClose={() => setReporting(false)} />
      <CloseAccountModal open={closing} consumerId={consumer.id} onClose={() => setClosing(false)} />
      <AssignMeterModal open={assigning} consumerId={consumer.id} onClose={() => setAssigning(false)} />
      <CorrectInstallationModal meter={correcting} onClose={() => setCorrecting(null)} />
      <RemoveMeterModal open={removing !== null} assignmentId={removing?.assignmentId ?? null} meterNo={removing?.meterNo ?? ""} onClose={() => setRemoving(null)} />
      <OpeningBalanceModal open={balancing} consumerId={consumer.id} onClose={() => setBalancing(false)} />
    </>
  );
}

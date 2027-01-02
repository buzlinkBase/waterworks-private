import { Descriptions, Drawer, Spin, Table, Tag, Typography } from "antd";
import { DeleteOutlined, PrinterOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney, formatReading } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { WARNING_COLOR } from "../constants/label.const";
import { useBill } from "../hooks/use-billing-queries";
import { billingApi } from "../services/billing.api";
import type { BillDetail, BillLine } from "../models/billing.model";

interface Props { billId: string | null; onClose: () => void; /** Left out where the bill is only being looked at. */ onRemove?: (bill: BillDetail) => void }

/** One bill as the consumer will read it: the readings, every line that makes up the charge, the total, and the dates. */
export function BillDrawer({ billId, onClose, onRemove }: Props) {
  const currency = useCurrency();
  const { data: bill, isLoading } = useBill(billId);

  return (
    <Drawer
      open={billId !== null} onClose={onClose} width={560} destroyOnHidden
      title={bill ? `${bill.consumerName} · ${bill.periodName}` : "Bill"}
      extra={bill && (
        <div className="flex gap-2">
          <PermissionGate permission="waterworks:Bill:Print">
            <Button icon={<PrinterOutlined />} onClick={() => void openFile(billingApi.url(`bills/${bill.id}/pdf`))}>Print</Button>
          </PermissionGate>
          {onRemove && (
            <PermissionGate permission="waterworks:Bill Run:Post">
              <Button danger icon={<DeleteOutlined />} onClick={() => onRemove(bill)}>Remove bill</Button>
            </PermissionGate>
          )}
        </div>
      )}
    >
      {isLoading || !bill ? (
        <div className="flex h-40 items-center justify-center"><Spin /></div>
      ) : (
        <div className="flex flex-col gap-4">
          <div>
            <Tag color={bill.state === "Draft" ? "blue" : bill.state === "Posted" ? "green" : "default"}>{bill.state}</Tag>
            {bill.billNumber ? <Typography.Text>Bill no. {bill.billNumber}</Typography.Text> : <Typography.Text type="secondary">Not numbered until it is posted</Typography.Text>}
            {bill.warnings.map((w) => <Tag key={w} color={WARNING_COLOR[w]} className="ml-2">{w}</Tag>)}
          </div>
          <Descriptions size="small" column={1} bordered>
            <Descriptions.Item label="Account">{bill.accountNo} · {bill.classification}</Descriptions.Item>
            <Descriptions.Item label="Address">{bill.address ?? "—"}</Descriptions.Item>
            {bill.careOf && <Descriptions.Item label="Care of">{bill.careOf}</Descriptions.Item>}
            <Descriptions.Item label="Place">{bill.barangayName} · {bill.zoneName} · {bill.routeName}</Descriptions.Item>
            <Descriptions.Item label="Meter">{bill.meterNo ?? "—"}</Descriptions.Item>
            <Descriptions.Item label="Reading">{formatReading(bill.previousReading)} → {formatReading(bill.currentReading)} = <strong>{formatReading(bill.consumption)} m³</strong>, read on {formatDate(bill.readOn)}</Descriptions.Item>
            {!!bill.coveredMonths?.length && (
              <Descriptions.Item label="Earlier months">
                {bill.coveredMonths.map((m) => <div key={m.name}>{m.name}{bill.meterNo && <>: {formatReading(m.usage)} m³{m.read ? "" : ", not read that month"}</>}</div>)}
              </Descriptions.Item>
            )}
            <Descriptions.Item label="Rate used">{bill.rateSetName}</Descriptions.Item>
          </Descriptions>
          <Table<BillLine>
            size="small" pagination={false} rowKey={(l) => `${l.kind}-${l.description}`} dataSource={bill.lines}
            columns={[
              { title: "Charge", dataIndex: "description" },
              { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
            ]}
            summary={() => (
              <>
                <Table.Summary.Row>
                  <Table.Summary.Cell index={0}><Typography.Text strong>Total due</Typography.Text></Table.Summary.Cell>
                  <Table.Summary.Cell index={1} align="right"><Typography.Text strong>{formatMoney(bill.amountToPay, currency)}</Typography.Text></Table.Summary.Cell>
                </Table.Summary.Row>
                {bill.advanceLeft > 0 && (
                  <Table.Summary.Row>
                    <Table.Summary.Cell index={0}>Advance left for the next bills</Table.Summary.Cell>
                    <Table.Summary.Cell index={1} align="right">{formatMoney(bill.advanceLeft, currency)}</Table.Summary.Cell>
                  </Table.Summary.Row>
                )}
              </>
            )}
          />
          <Descriptions size="small" column={2}>
            <Descriptions.Item label="Bill date">{formatDate(bill.billDate)}</Descriptions.Item>
            <Descriptions.Item label="Due">{formatDate(bill.dueDate)}</Descriptions.Item>
            <Descriptions.Item label="Penalty after">{formatDate(bill.penaltyDate)}</Descriptions.Item>
            <Descriptions.Item label="Disconnection">{formatDate(bill.disconnectionDate)}</Descriptions.Item>
          </Descriptions>
          {bill.state === "Draft" && (
            <Typography.Text type="secondary">The previous balance or advance is fixed when the bill is posted: it is what the ledger says at that moment.</Typography.Text>
          )}
        </div>
      )}
    </Drawer>
  );
}

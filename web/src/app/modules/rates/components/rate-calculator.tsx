import { useState } from "react";
import { Alert, Card, Form, InputNumber, Select, Table, Typography } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import type { RateSetDetail } from "../models/rate.model";
import { useCalculate } from "../hooks/use-rate-queries";

/** "Try it": what a consumption costs under the saved rate set, line by line, as it will appear on a bill. */
export function RateCalculator({ rateSet }: { rateSet: RateSetDetail }) {
  const currency = useCurrency();
  const calculate = useCalculate(rateSet.id);
  const lists = [...new Map(rateSet.tiers.map((t) => [`${t.classificationId}|${t.meterSize ?? ""}`, t])).values()];
  const [key, setKey] = useState<string | undefined>(lists[0] ? `${lists[0].classificationId}|${lists[0].meterSize ?? ""}` : undefined);
  const [consumption, setConsumption] = useState<number | null>(25);

  const run = () => {
    if (!key || consumption === null) return;
    const [classificationId, size] = key.split("|");
    calculate.mutate({ classificationId, meterSize: size || null, consumption });
  };

  return (
    <Card title="Try it" size="small">
      <Typography.Paragraph type="secondary">Check a price list with a consumption. Save your changes first; this uses the saved rate set.</Typography.Paragraph>
      <Form layout="vertical">
        <Form.Item label="Price list">
          <Select
            value={key} onChange={setKey}
            options={lists.map((t) => ({ value: `${t.classificationId}|${t.meterSize ?? ""}`, label: `${t.classificationName}${t.meterSize ? ` · ${t.meterSize}` : ""}` }))}
          />
        </Form.Item>
        <Form.Item label="Consumption (m³)">
          <InputNumber className="w-full" min={0} precision={3} value={consumption} onChange={setConsumption} onPressEnter={run} />
        </Form.Item>
        <Button type="primary" onClick={run} loading={calculate.isPending} disabled={!key || consumption === null}>Calculate</Button>
      </Form>
      {calculate.data && (
        <div className="mt-4">
          <Table
            size="small" pagination={false} rowKey="description" dataSource={calculate.data.lines}
            columns={[
              { title: "Charge", dataIndex: "description" },
              { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
            ]}
            summary={() => (
              <Table.Summary.Row>
                <Table.Summary.Cell index={0}><Typography.Text strong>Water charge</Typography.Text></Table.Summary.Cell>
                <Table.Summary.Cell index={1} align="right"><Typography.Text strong>{formatMoney(calculate.data!.total, currency)}</Typography.Text></Table.Summary.Cell>
              </Table.Summary.Row>
            )}
          />
        </div>
      )}
      {calculate.isError && <Alert className="mt-3" type="error" showIcon message="This price list could not be calculated." />}
    </Card>
  );
}

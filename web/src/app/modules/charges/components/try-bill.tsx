import { useEffect, useState } from "react";
import { Alert, Checkbox, InputNumber, Select, Spin, Table, Typography } from "antd";
import { useQuery } from "@tanstack/react-query";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { chargeApi } from "../services/charge.api";
import type { DiscountTypeRequest, PenaltyRequest, PreviewRequest, SurchargeRequest } from "../models/charge.model";
import { errorText } from "./step-modal";

interface Props {
  editingId: string | null;
  draftPenalty?: PenaltyRequest;
  draftDiscount?: DiscountTypeRequest;
  draftSurcharge?: SurchargeRequest;
  /** Show the unpaid-amount box (penalties only). */
  withOverdue?: boolean;
  /** Start from a consumer without discounts, with a box to add them. */
  discountsOptional?: boolean;
}

/**
 * "Try a bill": the real bill calculation with the saved charges and the one being edited, so the manager sees
 * the lines and the total before saving. Discounts are tried as if the consumer held every active one:
 * the bill then shows the one, or the ones that combine, that save the most.
 */
export function TryBill({ editingId, draftPenalty, draftDiscount, draftSurcharge, withOverdue, discountsOptional }: Props) {
  const currency = useCurrency();
  const { data: classifications } = useClassifications();
  const [classificationId, setClassificationId] = useState<string | undefined>();
  const [consumption, setConsumption] = useState<number>(21);
  const [overdue, setOverdue] = useState<number>(withOverdue ? 378 : 0);
  const [withDiscounts, setWithDiscounts] = useState(!discountsOptional);
  const [meterSize, setMeterSize] = useState<string | undefined>();
  useEffect(() => { if (!classificationId && classifications?.length) setClassificationId((classifications.find((c) => /resid/i.test(c.name)) ?? classifications[0]).id); }, [classifications, classificationId]);

  const request: PreviewRequest | null = classificationId
    ? { classificationId, consumption, date: null, overdueAmount: overdue, editingId, meterSize: meterSize ?? null, draftPenalty: draftPenalty ?? null, draftDiscount: draftDiscount ?? null, draftSurcharge: draftSurcharge ?? null, withoutDiscounts: !withDiscounts }
    : null;
  const { data, isFetching, error } = useQuery({
    queryKey: ["waterworks", "charges", "preview", request], queryFn: () => chargeApi.preview(request!), enabled: request !== null, retry: false, placeholderData: (previous) => previous,
  });

  return (
    <div>
      <Typography.Title level={5} className="!mb-2">Try a bill</Typography.Title>
      <div className="mb-3 flex flex-wrap items-end gap-3">
        <label className="flex flex-col text-xs text-gray-500">Classification
          <Select className="w-44" value={classificationId} onChange={setClassificationId} options={(classifications ?? []).map((c) => ({ value: c.id, label: c.name }))} />
        </label>
        <label className="flex flex-col text-xs text-gray-500">Used (m³)
          <InputNumber min={0} precision={3} value={consumption} onChange={(v) => setConsumption(v ?? 0)} />
        </label>
        {(data?.sizes?.length ?? 0) > 0 && (
          <label className="flex flex-col text-xs text-gray-500">Meter size
            <Select allowClear className="w-28" placeholder={data?.meterSize ?? "Any"} value={meterSize} onChange={setMeterSize} options={(data?.sizes ?? []).map((s) => ({ value: s, label: s }))} />
          </label>
        )}
        {withOverdue && (
          <label className="flex flex-col text-xs text-gray-500">Unpaid on an overdue bill
            <InputNumber min={0} precision={2} value={overdue} onChange={(v) => setOverdue(v ?? 0)} />
          </label>
        )}
        {discountsOptional && <Checkbox checked={withDiscounts} onChange={(e) => setWithDiscounts(e.target.checked)}>With the discounts</Checkbox>}
        {isFetching && <Spin size="small" />}
      </div>
      {error && <Alert type="warning" showIcon message={errorText(error)} />}
      {data && (
        <Table size="small" pagination={false} rowKey={(l, i) => `${l.kind}-${i}`} dataSource={data.lines}
          columns={[
            { title: "Line", dataIndex: "description" },
            { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
          ]}
          summary={() => (
            <Table.Summary.Row>
              <Table.Summary.Cell index={0}><strong>Charges of this bill</strong></Table.Summary.Cell>
              <Table.Summary.Cell index={1} align="right"><strong>{formatMoney(data.currentCharges, currency)}</strong></Table.Summary.Cell>
            </Table.Summary.Row>
          )} />
      )}
      {data && <Typography.Text type="secondary" className="text-xs">Rate: {data.rateName}</Typography.Text>}
    </div>
  );
}

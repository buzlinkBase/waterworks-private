import { useState } from "react";
import { Card, DatePicker, Statistic } from "antd";
import dayjs from "dayjs";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { useCollections } from "../hooks/use-cashiering-queries";
import type { CollectionReport } from "../models/cashiering.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

export default function Collections() {
  const currency = useCurrency();
  const [range, setRange] = useState<[dayjs.Dayjs, dayjs.Dayjs]>([dayjs().startOf("month"), dayjs()]);
  const { data, isLoading } = useCollections(range[0].format("YYYY-MM-DD"), range[1].format("YYYY-MM-DD"));
  return (
    <>
      <PageHeader title="Collections" subtitle="What was collected, by day, channel and cashier. Reversed payments are not counted."
        actions={<DatePicker.RangePicker allowClear={false} value={range} onChange={(v) => v?.[0] && v[1] && setRange([v[0], v[1]])} />} />
      <div className="mb-4 flex flex-wrap gap-4">
        <Card size="small"><Statistic title="Total collected" value={formatMoney(data?.total ?? 0, currency)} loading={isLoading} /></Card>
        <Card size="small"><Statistic title="Receipts" value={data?.count ?? 0} loading={isLoading} /></Card>
        {data?.byChannel.map((c) => <Card size="small" key={c.channelName}><Statistic title={`${c.channelName} (${c.count})`} value={formatMoney(c.amount, currency)} /></Card>)}
      </div>
      <Card>
        <FitTable<CollectionReport["rows"][number]> rowKey={(r) => `${r.date}|${r.channelName}|${r.cashierName}`} loading={isLoading} dataSource={data?.rows ?? []} pagination={{ pageSize: 31, hideOnSinglePage: true }}
          locale={{ emptyText: "Nothing collected in these dates." }}
          columns={[
            { title: "Date", dataIndex: "date", render: formatDate },
            { title: "Channel", dataIndex: "channelName" },
            { title: "Cashier", dataIndex: "cashierName" },
            { title: "Receipts", dataIndex: "count", align: "right" },
            { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
          ]} />
      </Card>
    </>
  );
}

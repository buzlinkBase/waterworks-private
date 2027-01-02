import { useState } from "react";
import { Alert, Card, DatePicker, Input, Select } from "antd";
import { DownloadOutlined } from "@ant-design/icons";
import { Link, useParams } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { exportApi } from "@/app/modules/exports/export.api";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { LEDGER_KIND_LABEL, LEDGER_KIND_OPTIONS } from "../constants/label.const";
import { useConsumer, useConsumerLedger } from "../hooks/use-consumer-queries";
import type { LedgerFilter, LedgerKind, LedgerLine } from "../models/consumer.model";

const PAGE_SIZE = 25;

/** One consumer's whole ledger, narrowed by date, type or words. */
export default function ConsumerLedger() {
  const { id } = useParams({ strict: false }) as { id: string };
  const currency = useCurrency();
  const { data: consumer } = useConsumer(id);
  const [filter, setFilter] = useState<LedgerFilter>({});
  const [page, setPage] = useState(1);
  const { data, isLoading, isFetching, isError } = useConsumerLedger(id, { ...filter, page, pageSize: PAGE_SIZE });

  const change = (patch: LedgerFilter) => { setFilter((f) => ({ ...f, ...patch })); setPage(1); };
  const filtered = Object.values(filter).some(Boolean);
  const money = (v: number) => (v === 0 ? "" : formatMoney(v, currency));

  return (
    <>
      <PageHeader
        title="Ledger"
        subtitle={consumer && <><Link to="/consumers/$id" params={{ id }}>{consumer.accountNo} · {consumer.name}</Link>{consumer.balance !== null && <> · Balance {formatMoney(consumer.balance, currency)}</>}</>}
        actions={
          <PermissionGate permission="waterworks:Ledger:Export">
            <Button icon={<DownloadOutlined />} onClick={() => void openFile(exportApi.ledger(id, filter), { download: `ledger-${consumer?.accountNo ?? id}.xlsx` })}>Export</Button>
          </PermissionGate>
        }
      />
      {isError && <Alert className="mb-4" type="error" showIcon message="This ledger could not be loaded." />}
      <Card>
        <div className="mb-4 flex flex-wrap gap-2">
          <Input.Search allowClear className="w-72" placeholder="Description, bill or receipt no." onSearch={(v) => change({ search: v || undefined })} />
          <DatePicker.RangePicker allowEmpty={[true, true]} onChange={(v) => change({ from: v?.[0]?.format("YYYY-MM-DD"), to: v?.[1]?.format("YYYY-MM-DD") })} />
          <Select<LedgerKind> allowClear placeholder="Any type" className="w-44" value={filter.kind} onChange={(v) => change({ kind: v })} options={LEDGER_KIND_OPTIONS} />
        </div>
        <FitTable<LedgerLine>
          rowKey="id" size="middle" loading={isLoading || isFetching} dataSource={data?.items ?? []}
          locale={{ emptyText: filtered ? "No entry matches these filters." : "Nothing in the ledger yet. Bills and payments will appear here." }}
          pagination={{
            current: page, pageSize: PAGE_SIZE, total: data?.total ?? 0, showSizeChanger: false, onChange: setPage,
            showTotal: (total) => `${total.toLocaleString()} ${total === 1 ? "entry" : "entries"}`,
          }}
          columns={[
            { title: "Date", dataIndex: "entryDate", width: 130, render: formatDate },
            { title: "Type", dataIndex: "kind", width: 130, render: (v: LedgerKind) => LEDGER_KIND_LABEL[v] ?? v },
            { title: "Description", dataIndex: "description" },
            { title: "Debit", dataIndex: "debit", align: "right", width: 140, render: money },
            { title: "Credit", dataIndex: "credit", align: "right", width: 140, render: money },
          ]}
        />
      </Card>
    </>
  );
}

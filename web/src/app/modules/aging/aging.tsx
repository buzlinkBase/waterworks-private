import { useState } from "react";
import { Card, DatePicker, Input, Table } from "antd";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { DownloadOutlined } from "@ant-design/icons";
import httpClient from "@onepunch/core/http/http-client";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { exportApi } from "@/app/modules/exports/export.api";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "aging");

interface Row { consumerId: string; accountNo: string; name: string; route: string; amounts: number[]; total: number }
interface Report { asOf: string; buckets: string[]; totals: number[]; total: number; rows: Row[] }

export default function AgingPage() {
  const currency = useCurrency();
  const client = useQueryClient();
  const [asOf, setAsOf] = useState<string | undefined>();
  const { data, isLoading } = useQuery({ queryKey: ["waterworks", "aging", asOf], queryFn: () => httpClient.getUnwrapped<Report>(ENDPOINT, { params: { asOf } }) });
  const { data: buckets } = useQuery({ queryKey: ["waterworks", "aging", "buckets"], queryFn: () => httpClient.getUnwrapped<{ boundaries: string }>(`${ENDPOINT}/buckets`) });
  const [draft, setDraft] = useState<string | null>(null);
  const save = useMutation({
    mutationFn: (boundaries: string) => httpClient.putUnwrapped(`${ENDPOINT}/buckets`, { boundaries }),
    onSuccess: () => client.invalidateQueries({ queryKey: ["waterworks", "aging"] }),
  });
  const money = (v: number) => (v === 0 ? "" : formatMoney(v, currency));

  return (
    <>
      <PageHeader
        title="Who owes, and for how long"
        subtitle="Unpaid charges by age, oldest first. The oldest balances are at the top."
        actions={
          <PermissionGate permission="waterworks:Ledger:Export">
            <Button icon={<DownloadOutlined />} onClick={() => void openFile(`${exportApi.aging(asOf)}`, { download: "aging.xlsx" })}>Export</Button>
          </PermissionGate>
        }
      />
      <Card>
        <div className="mb-3 flex flex-wrap items-end gap-4">
          <label>As of <DatePicker className="ml-2" onChange={(d) => setAsOf(d ? d.format("YYYY-MM-DD") : undefined)} /></label>
          <label>Buckets (days)
            <Input className="ml-2 w-40" value={draft ?? buckets?.boundaries ?? ""} onChange={(e) => setDraft(e.target.value)} />
          </label>
          <PermissionGate permission="waterworks:Location Settings:Edit">
            <Button disabled={draft === null} loading={save.isPending} onClick={async () => { await save.mutateAsync(draft!); setDraft(null); }}>Save buckets</Button>
          </PermissionGate>
        </div>
        <FitTable<Row> rowKey="consumerId" size="small" loading={isLoading} dataSource={data?.rows ?? []} pagination={{ pageSize: 25, hideOnSinglePage: true }}
          columns={[
            { title: "Account", dataIndex: "accountNo" }, { title: "Consumer", dataIndex: "name" }, { title: "Route", dataIndex: "route" },
            ...(data?.buckets ?? []).map((label, i) => ({ title: label, key: label, align: "right" as const, render: (_: unknown, r: Row) => money(r.amounts[i] ?? 0) })),
            { title: "Total", dataIndex: "total", align: "right", render: (v: number) => formatMoney(v, currency) },
          ]}
          summary={() => data && (
            <Table.Summary.Row>
              <Table.Summary.Cell index={0} colSpan={3}><strong>Total</strong></Table.Summary.Cell>
              {data.totals.map((t, i) => <Table.Summary.Cell key={i} index={i + 3} align="right"><strong>{money(t)}</strong></Table.Summary.Cell>)}
              <Table.Summary.Cell index={data.totals.length + 3} align="right"><strong>{formatMoney(data.total, currency)}</strong></Table.Summary.Cell>
            </Table.Summary.Row>
          )} />
      </Card>
    </>
  );
}

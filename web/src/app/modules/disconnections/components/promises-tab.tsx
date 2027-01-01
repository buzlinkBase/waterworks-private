import { useMemo, useState } from "react";
import { Card, Input, Select, Typography } from "antd";
import { Link } from "@tanstack/react-router";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { usePromises } from "../hooks/use-disconnection-queries";
import type { PaymentPromise, PromiseStatus } from "../models/disconnection.model";
import { CancelPromiseButton } from "./cancel-promise-button";
import { PROMISE_STATUS_OPTIONS, PromiseStatusTag } from "./promise-status";

/** Who promised to pay, by when, and whether they did. */
export function PromisesTab() {
  const currency = useCurrency();
  const { data, isLoading } = usePromises();
  const [search, setSearch] = useState("");
  const [status, setStatus] = useState<PromiseStatus | undefined>("Waiting");
  const rows = useMemo(() => {
    const text = search.trim().toLowerCase();
    return (data ?? []).filter((p) => (!status || p.status === status) && (!text || `${p.consumerName} ${p.accountNo}`.toLowerCase().includes(text)));
  }, [data, search, status]);
  return (
    <Card>
      <div className="mb-4 flex flex-wrap items-center gap-2">
        <Input allowClear className="w-64!" placeholder="Name or account" value={search} onChange={(e) => setSearch(e.target.value)} />
        <Select allowClear className="w-40" placeholder="Any status" value={status} onChange={setStatus} options={PROMISE_STATUS_OPTIONS} />
        <Typography.Text type="secondary">Promises from the last 90 days and those still to come.</Typography.Text>
      </div>
      <FitTable<PaymentPromise> rowKey="id" loading={isLoading} dataSource={rows} pagination={{ pageSize: 50, hideOnSinglePage: true }}
        locale={{ emptyText: "No promises found." }}
        columns={[
          { title: "Consumer", key: "c", render: (_, p) => <Link to="/consumers/$id" params={{ id: p.consumerId }}>{p.consumerName} · {p.accountNo}</Link> },
          { title: "Will pay by", dataIndex: "promisedOn", render: formatDate },
          { title: "Promised", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Paid", dataIndex: "paid", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Status", dataIndex: "status", render: (v: PromiseStatus) => <PromiseStatusTag status={v} /> },
          { title: "Note", dataIndex: "note", render: (v: string | null) => v ?? "—" },
          { title: "Recorded by", dataIndex: "recordedBy", render: (v: string, p) => `${v}, ${formatDate(p.recordedOn)}` },
          { title: "", key: "a", render: (_, p) => p.holds && <CancelPromiseButton id={p.id} /> },
        ]} />
    </Card>
  );
}

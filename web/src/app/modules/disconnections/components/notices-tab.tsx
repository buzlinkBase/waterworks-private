import { useState } from "react";
import { Alert, Card, Tag, Typography } from "antd";
import { PrinterOutlined } from "@ant-design/icons";
import { Link } from "@tanstack/react-router";
import dayjs from "dayjs";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { useNotices } from "../hooks/use-disconnection-queries";
import type { Notice } from "../models/disconnection.model";
import { disconnectionApi } from "../services/disconnection.api";

/** Who has a bill past its due date, to print a notice for before anyone is listed. */
export function NoticesTab() {
  const currency = useCurrency();
  const { data, isLoading } = useNotices();
  const [selected, setSelected] = useState<string[]>([]);
  const [printing, setPrinting] = useState(false);
  const print = async () => {
    setPrinting(true);
    await openFile(disconnectionApi.noticesPdf, { body: { consumerIds: selected } });
    setPrinting(false);
  };
  return (
    <Card>
      <Alert className="mb-4!" type="info" showIcon message="Give a notice first. Choose the consumers and print one page each, with a slip to sign. Nothing is cut or charged by printing." />
      <div className="mb-4 flex flex-wrap items-center gap-2">
        <Button type="primary" icon={<PrinterOutlined />} disabled={selected.length === 0} loading={printing} onClick={() => void print()}>Print notices{selected.length ? ` (${selected.length})` : ""}</Button>
        <Typography.Text type="secondary">{data ? `${data.length} with a bill past its due date` : ""}</Typography.Text>
      </div>
      <FitTable<Notice> rowKey="consumerId" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 50, hideOnSinglePage: true }}
        locale={{ emptyText: "Nobody has a bill past its due date." }}
        rowSelection={{ selectedRowKeys: selected, onChange: (keys) => setSelected(keys as string[]) }}
        columns={[
          { title: "Consumer", key: "c", render: (_, n) => <Link to="/consumers/$id" params={{ id: n.consumerId }}>{n.name} · {n.accountNo}</Link> },
          { title: "Route", dataIndex: "routeName" },
          { title: "Unpaid bills", key: "b", align: "right", render: (_, n) => n.bills.length },
          { title: "Past due", dataIndex: "amountDue", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Oldest due date", key: "d", render: (_, n) => formatDate(n.bills[0]?.dueDate) },
          { title: "Can be cut from", dataIndex: "cutFrom", render: (v: string) => (dayjs(v).isAfter(dayjs(), "day") ? formatDate(v) : <Tag color="red">Now</Tag>) },
        ]} />
    </Card>
  );
}

import { useMemo, useState } from "react";
import { Card, Input, Select, Tag, Typography } from "antd";
import { DownloadOutlined, PlusOutlined, UploadOutlined } from "@ant-design/icons";
import { Link, useNavigate } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { exportApi } from "@/app/modules/exports/export.api";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { useBarangays, useRoutes, useZones } from "@/app/modules/structure/hooks/use-structure-queries";
import { STATE_COLOR, STATE_OPTIONS } from "../constants/label.const";
import { useConsumers } from "../hooks/use-consumer-queries";
import type { ConsumerListItem, ConsumerQuery, ConsumerState } from "../models/consumer.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const PAGE_SIZE = 25;

export default function ConsumerList() {
  const navigate = useNavigate();
  const currency = useCurrency();
  const [query, setQuery] = useState<ConsumerQuery>({ page: 1, pageSize: PAGE_SIZE });
  const { data, isLoading, isFetching } = useConsumers(query);
  const { data: classifications } = useClassifications();
  const { data: barangays } = useBarangays();
  const { data: zones } = useZones(query.barangayId);
  const { data: routes } = useRoutes(query.zoneId);

  const change = (patch: Partial<ConsumerQuery>) => setQuery((q) => ({ ...q, ...patch, page: 1 }));
  // Balances arrive only for callers who may see money, so the column appears only for them.
  const showBalance = useMemo(() => (data?.items ?? []).some((c) => c.balance !== null), [data]);

  return (
    <>
      <PageHeader
        title="Consumers"
        subtitle="Everyone this location bills, by barangay, zone and route."
        actions={
          <>
            <PermissionGate permission="waterworks:Consumer:Export">
              <Button icon={<DownloadOutlined />} onClick={() => void openFile(exportApi.consumers({
                search: query.search, barangayId: query.barangayId, zoneId: query.zoneId, routeId: query.routeId, classificationId: query.classificationId, state: query.state,
              }), { download: "consumers.xlsx" })}>Export</Button>
            </PermissionGate>
            <PermissionGate permission="waterworks:Data Import:Run">
              <Button icon={<UploadOutlined />} onClick={() => navigate({ to: "/import" })}>Import</Button>
            </PermissionGate>
            <PermissionGate permission="waterworks:Consumer:Create">
              <Button type="primary" icon={<PlusOutlined />} onClick={() => navigate({ to: "/consumers/new" })}>New consumer</Button>
            </PermissionGate>
          </>
        }
      />
      <Card>
        <div className="mb-4 flex flex-wrap gap-2">
          <Input.Search
            allowClear className="w-72" placeholder="Name, account, address or meter no."
            onSearch={(value) => change({ search: value || undefined })}
          />
          <Select
            allowClear showSearch optionFilterProp="label" placeholder="Barangay" className="w-44"
            value={query.barangayId}
            onChange={(v) => change({ barangayId: v, zoneId: undefined, routeId: undefined })}
            options={(barangays ?? []).map((b) => ({ value: b.id, label: b.name }))}
          />
          <Select
            allowClear showSearch optionFilterProp="label" placeholder="Zone" className="w-40"
            value={query.zoneId} disabled={!query.barangayId}
            onChange={(v) => change({ zoneId: v, routeId: undefined })}
            options={(zones ?? []).map((z) => ({ value: z.id, label: z.name }))}
          />
          <Select
            allowClear showSearch optionFilterProp="label" placeholder="Route" className="w-40"
            value={query.routeId} disabled={!query.zoneId}
            onChange={(v) => change({ routeId: v })}
            options={(routes ?? []).map((r) => ({ value: r.id, label: r.name }))}
          />
          <Select
            allowClear placeholder="Classification" className="w-40"
            value={query.classificationId} onChange={(v) => change({ classificationId: v })}
            options={(classifications ?? []).map((c) => ({ value: c.id, label: c.name }))}
          />
          <Select
            allowClear placeholder="Status" className="w-36"
            value={query.state} onChange={(v: ConsumerState | undefined) => change({ state: v })}
            options={STATE_OPTIONS}
          />
        </div>
        <FitTable<ConsumerListItem>
          rowKey="id"
          size="middle"
          loading={isLoading || isFetching}
          dataSource={data?.items ?? []}
          locale={{
            emptyText: (
              <Typography.Text type="secondary">
                {query.search || query.barangayId || query.classificationId || query.state
                  ? "No consumer matches these filters."
                  : "No consumers yet. Add one, or import your list."}
              </Typography.Text>
            ),
          }}
          pagination={{
            current: data?.page ?? 1,
            pageSize: data?.pageSize ?? PAGE_SIZE,
            total: data?.total ?? 0,
            showSizeChanger: false,
            showTotal: (total) => `${total.toLocaleString()} consumers`,
            onChange: (page) => setQuery((q) => ({ ...q, page })),
          }}
          columns={[
            {
              title: "Account no.", dataIndex: "accountNo", width: 130,
              render: (v: string, row) => <Link to="/consumers/$id" params={{ id: row.id }}>{v}</Link>,
            },
            { title: "Name", dataIndex: "name" },
            { title: "Address", dataIndex: "address", ellipsis: true, render: (v: string | null) => v ?? "—" },
            { title: "Class", dataIndex: "classificationName", width: 120 },
            {
              title: "Place", key: "place", width: 240,
              render: (_, row) => `${row.barangayName} · ${row.zoneName} · ${row.routeName} #${row.sequence}`,
            },
            { title: "Meter", dataIndex: "meterNo", width: 110, render: (v: string | null) => v ?? "—" },
            ...(showBalance
              ? [{
                  title: "Balance", dataIndex: "balance", width: 130, align: "right" as const,
                  render: (v: number | null) => formatMoney(v, currency),
                }]
              : []),
            {
              title: "Status", dataIndex: "state", width: 120,
              render: (v: ConsumerState) => <Tag color={STATE_COLOR[v]}>{v}</Tag>,
            },
          ]}
        />
      </Card>
    </>
  );
}

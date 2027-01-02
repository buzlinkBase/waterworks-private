import { useState } from "react";
import { Alert, Card, Checkbox, Input, Select, Tag } from "antd";
import { EditOutlined } from "@ant-design/icons";
import { Link } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { AssetFormModal } from "../components/asset-form-modal";
import { ASSET_KIND_LABEL, choices, CONDITION_COLOR, CONDITION_LABEL } from "../constants/label.const";
import { MAINTENANCE_MANAGE } from "../constants/permission.const";
import { useZoneChoices } from "../hooks/use-choices";
import { useAssets } from "../hooks/use-maintenance-queries";
import type { Asset, AssetCondition, AssetKind, AssetQuery } from "../models/maintenance.model";

/** Pumps, tanks, valves, lines: what the water system is made of, how it holds up and what it costs to keep. */
export default function Assets() {
  const currency = useCurrency();
  const zones = useZoneChoices();
  const [query, setQuery] = useState<AssetQuery>({});
  const change = (part: Partial<AssetQuery>) => setQuery((q) => ({ ...q, ...part }));
  const [editing, setEditing] = useState<Asset | "new" | null>(null);
  const { data, isLoading, isError } = useAssets(query);
  return (
    <>
      <PageHeader title="Assets" subtitle="Pumps, tanks, valves, hydrants and lines, with their repairs and what they cost."
        actions={<PermissionGate permission={MAINTENANCE_MANAGE}><Button type="primary" onClick={() => setEditing("new")}>Add an asset</Button></PermissionGate>} />
      <Card>
        <div className="mb-4 flex flex-wrap items-center gap-2">
          <Input.Search allowClear className="w-72!" placeholder="Code, name or serial number" onSearch={(v) => change({ search: v.trim() || undefined })} />
          <Select allowClear className="w-40" placeholder="Kind" value={query.kind} onChange={(kind?: AssetKind) => change({ kind })} options={choices(ASSET_KIND_LABEL)} />
          <Select allowClear className="w-40" placeholder="Condition" value={query.condition} onChange={(condition?: AssetCondition) => change({ condition })} options={choices(CONDITION_LABEL)} />
          {zones.allowed && <Select allowClear showSearch optionFilterProp="label" className="w-48" placeholder="Zone" value={query.zoneId} onChange={(zoneId?: string) => change({ zoneId })} options={zones.options} />}
          <Checkbox checked={!!query.all} onChange={(e) => change({ all: e.target.checked || undefined })}>Show retired</Checkbox>
        </div>
        {isError && <Alert className="mb-4" type="error" showIcon message="The assets could not be loaded." />}
        <FitTable<Asset> rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 50, hideOnSinglePage: true, showSizeChanger: false }} locale={{ emptyText: "No assets yet. Add your pumps, tanks and main valves first." }}
          columns={[
            { title: "Code", dataIndex: "code", sorter: (a, b) => a.code.localeCompare(b.code) },
            { title: "Name", dataIndex: "name", render: (v: string, a) => <><Link to={"/maintenance/assets/$id" as never} params={{ id: a.id } as never}>{v}</Link>{!a.isActive && <Tag className="ml-2">Retired</Tag>}</> },
            { title: "Kind", dataIndex: "kind", render: (v: AssetKind) => ASSET_KIND_LABEL[v] },
            { title: "Where", key: "w", render: (_, a) => [a.address, a.zoneName].filter(Boolean).join(" · ") || "—" },
            { title: "Condition", dataIndex: "condition", render: (v: AssetCondition) => <Tag color={CONDITION_COLOR[v]}>{CONDITION_LABEL[v]}</Tag> },
            { title: "Open jobs", dataIndex: "openJobs", align: "right", sorter: (a, b) => a.openJobs - b.openJobs },
            { title: "Failures", dataIndex: "failures", align: "right", sorter: (a, b) => a.failures - b.failures },
            { title: "Cost of the work", dataIndex: "repairCost", align: "right", sorter: (a, b) => a.repairCost - b.repairCost, render: (v: number) => formatMoney(v, currency) },
            { title: "Last job", dataIndex: "lastJobAt", render: formatDate },
            { title: "Next care", dataIndex: "nextCareOn", render: formatDate },
            { title: "", key: "x", render: (_, a) => <PermissionGate permission={MAINTENANCE_MANAGE}><IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(a)} /></PermissionGate> },
          ]} />
      </Card>
      <AssetFormModal open={editing !== null} editing={editing === "new" ? null : editing} onClose={() => setEditing(null)} />
    </>
  );
}

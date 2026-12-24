import { Card, Tag } from "antd";
import { LockOutlined, PlusOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { PageHeader } from "@/shared/components/page-header";
import { formatDate } from "@/shared/utils/format";
import { METHOD_LABEL, SCOPE_LABEL, STATUS_COLOR } from "../constants/label.const";
import { useRateSets } from "../hooks/use-rate-queries";
import type { RateSetListItem } from "../models/rate.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

export default function RateList() {
  const navigate = useNavigate();
  const { data, isLoading } = useRateSets();

  return (
    <>
      <PageHeader
        title="Rates"
        subtitle="The tariff: what a consumption costs, per classification. A new tariff is a new rate set from a date; an old one is kept so old bills can be explained."
        actions={
          <>
            <ImportButton kinds={["rates"]} />
            <PermissionGate permission="waterworks:Rates:Create">
              <Button type="primary" icon={<PlusOutlined />} onClick={() => navigate({ to: "/rates/new" })}>New rate set</Button>
            </PermissionGate>
          </>
        }
      />
      <Card>
        <FitTable<RateSetListItem>
          rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={false}
          locale={{ emptyText: "No rates yet. Add the tariff before the first bill run." }}
          onRow={(row) => ({ onClick: () => navigate({ to: "/rates/$id", params: { id: row.id } }), className: "cursor-pointer" })}
          columns={[
            { title: "Name", dataIndex: "name", render: (v: string, row) => <>{v} {row.isLocked && <LockOutlined title="Used by bills" />}</> },
            { title: "Applies to", key: "scope", render: (_, row) => (row.scope === "Location" ? SCOPE_LABEL.Location : `${SCOPE_LABEL[row.scope].replace(/^An? |^One /, "")}: ${row.scopeName}`) },
            { title: "Method", dataIndex: "method", render: (v: keyof typeof METHOD_LABEL) => METHOD_LABEL[v] },
            { title: "From", dataIndex: "effectiveFrom", render: formatDate },
            { title: "To", dataIndex: "effectiveTo", render: (v: string | null) => (v ? formatDate(v) : "No end") },
            { title: "Price lists", dataIndex: "tierCount", align: "right", render: (v: number) => `${v} tiers` },
            { title: "Status", dataIndex: "status", render: (v: RateSetListItem["status"]) => <Tag color={STATUS_COLOR[v]}>{v}</Tag> },
          ]}
        />
      </Card>
    </>
  );
}

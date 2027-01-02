import { useState } from "react";
import { Alert, Card, Col, Descriptions, Row, Spin, Tag } from "antd";
import { EditOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { useNavigate, useParams } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { KpiTile } from "@/app/modules/analytics/components/kpi-tile";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { AssetFormModal } from "../components/asset-form-modal";
import { JobsTable } from "../components/jobs-table";
import { ReportProblemModal } from "../components/report-problem-modal";
import { ASSET_KIND_LABEL, CONDITION_COLOR, CONDITION_LABEL } from "../constants/label.const";
import { JOB_VIEW, MAINTENANCE_MANAGE, REQUEST_CREATE } from "../constants/permission.const";
import { useAsset, useJobOrders } from "../hooks/use-maintenance-queries";

/** One asset: what it is, how often it failed, and every job done on it. */
export default function AssetDetail() {
  const { id } = useParams({ strict: false }) as { id: string };
  const navigate = useNavigate();
  const currency = useCurrency();
  const { data: asset, isLoading, isError } = useAsset(id);
  const seesJobs = useHasPermission(JOB_VIEW);
  const jobs = useJobOrders({ assetId: id, page: 1, pageSize: 200 }, seesJobs);
  const [mode, setMode] = useState<"edit" | "report" | null>(null);
  if (isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  if (isError || !asset) return <Alert type="error" showIcon message="This asset could not be loaded." />;
  const ends = asset.installedOn && asset.lifeYears ? dayjs(asset.installedOn).add(asset.lifeYears, "year") : null;
  return (
    <>
      <PageHeader title={asset.name} subtitle={<span className="inline-flex items-center gap-2">{asset.code} · {ASSET_KIND_LABEL[asset.kind]}<Tag className="m-0" color={CONDITION_COLOR[asset.condition]}>{CONDITION_LABEL[asset.condition]}</Tag>{!asset.isActive && <Tag className="m-0">Retired</Tag>}</span>}
        actions={
          <>
            {asset.isActive && <PermissionGate permission={REQUEST_CREATE}><Button onClick={() => setMode("report")}>Report a problem</Button></PermissionGate>}
            <PermissionGate permission={MAINTENANCE_MANAGE}><Button icon={<EditOutlined />} onClick={() => setMode("edit")}>Edit</Button></PermissionGate>
          </>
        } />
      <div className="flex flex-col gap-4">
        {ends && ends.isBefore(dayjs()) && <Alert type="warning" showIcon message={`Past its expected life since ${ends.format("MMMM YYYY")}. Plan its replacement.`} />}
        <Row gutter={[16, 16]}>
          <Col xs={12} lg={6}><KpiTile title="Failures repaired" value={asset.failures} hint={`${asset.jobs} job${asset.jobs === 1 ? "" : "s"} done in all`} /></Col>
          <Col xs={12} lg={6}><KpiTile title="Open jobs" value={asset.openJobs} warn={asset.openJobs > 0} link={(v) => (asset.openJobs > 0 && seesJobs ? <a onClick={() => void navigate({ to: "/job-orders", search: { assetId: asset.id } } as never)}>{v}</a> : v)} /></Col>
          <Col xs={12} lg={6}><KpiTile title="Cost of the work" value={formatMoney(asset.repairCost, currency)} hint={asset.cost ? `${Math.round((100 * asset.repairCost) / asset.cost)}% of its price` : undefined} /></Col>
          <Col xs={12} lg={6}><KpiTile title="Next care" value={formatDate(asset.nextCareOn)} hint={`Last job ${formatDate(asset.lastJobAt)}`} /></Col>
        </Row>
        <Card title="Details">
          <Descriptions size="small" column={{ xs: 1, md: 2 }}>
            <Descriptions.Item label="Where">{[asset.address, asset.zoneName].filter(Boolean).join(" · ") || "—"}{asset.latitude !== null && asset.longitude !== null && <>{" "}<a href={`https://www.google.com/maps/dir/?api=1&destination=${asset.latitude},${asset.longitude}`} target="_blank" rel="noreferrer">Directions</a></>}</Descriptions.Item>
            <Descriptions.Item label="Specification">{asset.specification ?? "—"}</Descriptions.Item>
            <Descriptions.Item label="Manufacturer">{asset.manufacturer ?? "—"}</Descriptions.Item>
            <Descriptions.Item label="Serial number">{asset.serialNo ?? "—"}</Descriptions.Item>
            <Descriptions.Item label="Installed on">{formatDate(asset.installedOn)}</Descriptions.Item>
            <Descriptions.Item label="Expected life">{asset.lifeYears ? `${asset.lifeYears} years${ends ? `, until ${ends.format("MMMM YYYY")}` : ""}` : "—"}</Descriptions.Item>
            <Descriptions.Item label="Price when bought">{formatMoney(asset.cost, currency)}</Descriptions.Item>
            {asset.notes && <Descriptions.Item label="Notes" span={2}>{asset.notes}</Descriptions.Item>}
          </Descriptions>
        </Card>
        {seesJobs && <Card title="Jobs done on it"><JobsTable jobs={jobs.data?.items ?? []} loading={jobs.isLoading} /></Card>}
      </div>
      <AssetFormModal open={mode === "edit"} editing={asset} onClose={() => setMode(null)} />
      <ReportProblemModal open={mode === "report"} start={{ assetId: asset.id, source: "FieldStaff" }} onClose={() => setMode(null)} />
    </>
  );
}

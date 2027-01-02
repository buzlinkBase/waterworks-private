import { useMemo, useState } from "react";
import { Alert, Card, Checkbox, Descriptions, Empty, Select, Spin, Tag, Typography, theme } from "antd";
import { EnvironmentOutlined } from "@ant-design/icons";
import { Link } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useChartTheme } from "@/app/modules/analytics/components/chart-theme";
import { STATE_COLOR } from "@/app/modules/consumers/constants/label.const";
import { ImportButton } from "@/app/modules/import/components/import-button";
import { PageHeader } from "@/shared/components/page-header";
import { ConsumerMapView } from "../components/consumer-map-view";
import LocationPicker from "../components/location-picker";
import { useConsumerMap, usePlaceConsumer } from "../hooks/use-consumer-map";
import type { ConsumerMap as MapData, MapConsumer, MapLayer } from "../models/map.model";
import { classificationColors, isPlaced, shapesOf, within, zoneColors, type PlaceFilter } from "../utils/map-shapes";

const LAYERS: { value: MapLayer; label: string }[] = [
  { value: "barangays", label: "Barangays" }, { value: "zones", label: "Zones" }, { value: "routes", label: "Routes" }, { value: "points", label: "Consumers" },
];
const NOTHING: MapData = { routes: [], classifications: [], consumers: [] };

/** One choice per id, in the order they come. */
const choices = (pairs: [id: string, name: string][]) => [...new Map(pairs)].map(([value, label]) => ({ value, label }));

export default function ConsumerMapPage() {
  const { data = NOTHING, isLoading, isError } = useConsumerMap();
  const { series } = useChartTheme(2);
  const { token } = theme.useToken();
  const [filter, setFilter] = useState<PlaceFilter>({});
  const [layers, setLayers] = useState<MapLayer[]>(LAYERS.map((l) => l.value));
  const place = usePlaceConsumer();
  const [placing, setPlacing] = useState<MapConsumer | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const colors = useMemo(() => zoneColors(data.routes, series), [data, series]);
  const shown = useMemo(() => within(data, filter), [data, filter]);
  const classColors = useMemo(() => classificationColors(data.classifications, series, token.colorTextSecondary), [data, series, token.colorTextSecondary]);
  const shapes = useMemo(() => shapesOf(shown, colors, classColors, token.colorTextSecondary), [shown, colors, classColors, token.colorTextSecondary]);
  const legend = useMemo(() => {
    const used = new Set(shapes.points.map((p) => p.consumer.classificationId));
    return data.classifications.filter((c) => used.has(c.id));
  }, [data, shapes]);
  const routeById = useMemo(() => new Map(data.routes.map((r) => [r.id, r])), [data]);
  const unplaced = useMemo(() => shown.consumers.filter((c) => !isPlaced(c)), [shown]);

  if (isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  if (isError) return <Alert type="error" showIcon message="The map could not be loaded." />;

  const change = (next: PlaceFilter) => { setFilter(next); setSelectedId(null); };
  const selected = shapes.points.find((p) => p.consumer.id === selectedId)?.consumer;
  const placeName = (routeId: string) => { const r = routeById.get(routeId); return r ? `${r.barangayName} · ${r.zoneName} · ${r.name}` : "—"; };

  return (
    <>
      <PageHeader title="Map" subtitle="Where your consumers are, with the barangays, zones and routes they make up."
        actions={<ImportButton kinds={["consumers"]} />} />
      <Card>
        <div className="mb-4 flex flex-wrap items-center gap-2">
          <Select allowClear showSearch optionFilterProp="label" placeholder="Barangay" className="w-44" value={filter.barangayId}
            onChange={(barangayId) => change({ barangayId })} options={choices(data.routes.map((r) => [r.barangayId, r.barangayName]))} />
          <Select allowClear showSearch optionFilterProp="label" placeholder="Zone" className="w-40" value={filter.zoneId} disabled={!filter.barangayId}
            onChange={(zoneId) => change({ barangayId: filter.barangayId, zoneId })}
            options={choices(within(data, { barangayId: filter.barangayId }).routes.map((r) => [r.zoneId, r.zoneName]))} />
          <Select allowClear showSearch optionFilterProp="label" placeholder="Route" className="w-40" value={filter.routeId} disabled={!filter.zoneId}
            onChange={(routeId) => change({ ...filter, routeId })}
            options={choices(within(data, { zoneId: filter.zoneId }).routes.map((r) => [r.id, r.name]))} />
          <Checkbox.Group className="sm:ml-auto" value={layers} onChange={(v) => setLayers(v)} options={LAYERS} />
        </div>
        {shapes.points.length === 0 ? (
          <Empty description={shown.consumers.length === 0 ? "No consumers here yet." : "None of these consumers has a location yet. Press Add location below, or import the latitude and longitude."} />
        ) : (
          <>
            <ConsumerMapView shapes={shapes} fitKey={JSON.stringify(filter)} layers={layers} selectedId={selectedId} onSelect={setSelectedId} />
            {layers.includes("points") && (
              <ul aria-label="Dot colors by classification" className="mt-3 mb-0 flex list-none flex-wrap gap-x-4 gap-y-1 p-0">
                {legend.map((c) => (
                  <li key={c.id} className="flex items-center gap-2">
                    <span aria-hidden className="size-3 shrink-0 rounded-full" style={{ background: classColors.get(c.id) }} />{c.name}
                  </li>
                ))}
              </ul>
            )}
            {selected ? (
              <Descriptions className="mt-4" size="small" column={{ xs: 1, md: 3 }} title={<Link to="/consumers/$id" params={{ id: selected.id }}>{selected.name}</Link>}
                extra={<PermissionGate permission="waterworks:Consumer:Edit"><Button icon={<EnvironmentOutlined />} onClick={() => setPlacing(selected)}>Move</Button></PermissionGate>}
                items={[
                  { key: "account", label: "Account no.", children: selected.accountNo },
                  { key: "state", label: "Status", children: <Tag color={STATE_COLOR[selected.state]}>{selected.state}</Tag> },
                  { key: "class", label: "Classification", children: data.classifications.find((c) => c.id === selected.classificationId)?.name ?? "—" },
                  { key: "order", label: "Walking order", children: selected.sequence },
                  { key: "address", label: "Address", children: selected.address ?? "—" },
                  { key: "place", label: "Place", children: placeName(selected.routeId) },
                ]} />
            ) : (
              <Typography.Paragraph type="secondary" className="mt-3 mb-0">
                Click a consumer for details. A dot has the color of its classification, and a hollow one is not active. Lines and outlines have the color of their zone. Lines follow the walking order, not the streets. Outlines go around the consumers and are not official boundaries.
              </Typography.Paragraph>
            )}
          </>
        )}
      </Card>
      {unplaced.length > 0 && (
        <Card className="mt-4" size="small" title={`Not on the map: ${unplaced.length.toLocaleString()} of ${shown.consumers.length.toLocaleString()} consumers have no location`}>
          <FitTable<MapConsumer>
            rowKey="id" size="small" dataSource={unplaced} pagination={{ pageSize: 10, hideOnSinglePage: true, showSizeChanger: false }}
            columns={[
              { title: "Account no.", dataIndex: "accountNo", width: 130 },
              { title: "Name", dataIndex: "name", render: (v: string, c) => <Link to="/consumers/$id" params={{ id: c.id }}>{v}</Link> },
              { title: "Address", dataIndex: "address", ellipsis: true, render: (v: string | null) => v ?? "—" },
              { title: "Place", key: "place", render: (_, c) => placeName(c.routeId) },
              {
                title: "", key: "set", width: 130,
                render: (_, c) => <PermissionGate permission="waterworks:Consumer:Edit"><Button type="link" size="small" onClick={() => setPlacing(c)}>Add location</Button></PermissionGate>,
              },
            ]}
          />
        </Card>
      )}
      {placing && (
        <LocationPicker title={`Location of ${placing.name}`} okText="Save location" routeId={placing.routeId} consumerId={placing.id}
          value={isPlaced(placing) ? [placing.latitude, placing.longitude] : null} onClose={() => setPlacing(null)}
          onPick={async (at) => { await place.mutateAsync({ id: placing.id, at }); setSelectedId(placing.id); }} />
      )}
    </>
  );
}

import { Select } from "antd";
import { useReportRoutes } from "./use-report-catalog";

interface Place { zoneId?: string; routeId?: string }

/** Narrows a report to a zone, or to one route. A route brings its zone with it; another zone lets go of the route. */
export function PlaceFilter({ zoneId, routeId, onChange }: Place & { onChange: (place: Place) => void }) {
  const { data, isLoading, isError } = useReportRoutes();
  const routes = data ?? [];
  // Two barangays can each have a Zone 1, so the barangay is part of the name.
  const zones = [...new Map(routes.map((r) => [r.zoneId, { value: r.zoneId, label: `${r.zoneName}, ${r.barangayName}` }])).values()];
  const shown = zoneId ? routes.filter((r) => r.zoneId === zoneId) : routes;
  const common = { allowClear: true, showSearch: true, optionFilterProp: "label", loading: isLoading, status: isError ? "error" : undefined } as const;
  return (
    <>
      <label className="flex flex-col gap-1">Zone
        <Select {...common} className="w-56" placeholder="All zones" value={isLoading ? undefined : zoneId} options={zones} onChange={(v?: string) => onChange({ zoneId: v, routeId: undefined })} />
      </label>
      <label className="flex flex-col gap-1">Route
        <Select {...common} className="w-56" placeholder="All routes" value={isLoading ? undefined : routeId}
          options={shown.map((r) => ({ value: r.id, label: zoneId ? r.name : `${r.name}, ${r.zoneName}, ${r.barangayName}` }))}
          onChange={(v?: string) => onChange({ zoneId: routes.find((r) => r.id === v)?.zoneId ?? zoneId, routeId: v })} />
      </label>
    </>
  );
}

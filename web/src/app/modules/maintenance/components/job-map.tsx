import { useEffect, useMemo } from "react";
import { Alert, theme } from "antd";
import { useNavigate } from "@tanstack/react-router";
import L from "leaflet";
import { MAP_CLASS, mapLabel, useLeafletMap } from "@/app/modules/map/hooks/use-leaflet-map";
import { JOB_STATUS_LABEL, PRIORITIES } from "../constants/label.const";
import type { JobOrder, Priority } from "../models/maintenance.model";

/** The unfinished jobs where they are, colored by priority. A ring means it is late. Clicking one opens it. */
export default function JobMap({ jobs }: { jobs: JobOrder[] }) {
  const { box, map } = useLeafletMap();
  const { token } = theme.useToken();
  const navigate = useNavigate();
  const placed = useMemo(() => jobs.filter((j) => j.latitude !== null && j.longitude !== null), [jobs]);
  const colors: Record<Priority, string> = useMemo(() => ({ Emergency: token.colorError, High: token.colorWarning, Normal: token.colorPrimary, Low: token.colorTextSecondary }), [token]);
  // Only when other jobs are shown: a refresh leaves the map where the person moved it.
  const fitKey = placed.map((j) => j.id).sort().join();

  useEffect(() => {
    if (!map.current) return;
    if (placed.length > 0) map.current.fitBounds(L.latLngBounds(placed.map((j) => [Number(j.latitude), Number(j.longitude)])), { padding: [32, 32], maxZoom: 16 });
    else map.current.setView([12.3, 122.6], 6);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [map, fitKey]);

  useEffect(() => {
    if (!map.current) return;
    const drawn = L.layerGroup().addTo(map.current);
    // The most urgent last, so they lie on top.
    for (const j of [...placed].reverse()) {
      const late = j.repair === "Late" || (j.response === "Late" && !j.startedAt);
      L.circleMarker([Number(j.latitude), Number(j.longitude)], { radius: 9, weight: late ? 4 : 2, color: late ? token.colorText : "#ffffff", fillColor: colors[j.priority], fillOpacity: 1 })
        .bindTooltip(mapLabel(`${j.jobNumber} · ${j.problemType} · ${JOB_STATUS_LABEL[j.status]}${late ? " · Late" : ""}`))
        .on("click", () => void navigate({ to: "/job-orders/$id", params: { id: j.id } } as never)).addTo(drawn);
    }
    return () => { drawn.remove(); };
  }, [map, placed, colors, token.colorText, navigate]);

  const without = jobs.length - placed.length;
  return (
    <div className="flex flex-col gap-3">
      <div className="flex flex-wrap gap-4">
        {PRIORITIES.map((p) => <span key={p} className="inline-flex items-center gap-2"><svg width="12" height="12" aria-hidden><circle cx="6" cy="6" r="6" fill={colors[p]} /></svg>{p}</span>)}
        <span className="text-gray-500">A dark ring: late</span>
      </div>
      {without > 0 && <Alert type="info" showIcon message={`${without} job${without === 1 ? " has" : "s have"} no place on the map. See ${without === 1 ? "it" : "them"} in the list.`} />}
      <div ref={box} role="region" aria-label="Map of the open jobs" className={`${MAP_CLASS} h-[60vh] min-h-80`} />
    </div>
  );
}

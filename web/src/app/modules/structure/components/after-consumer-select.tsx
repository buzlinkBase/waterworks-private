import { useMemo } from "react";
import { Select } from "antd";
import { useRouteWalk } from "../hooks/use-structure-queries";

interface Props {
  /** The route of the new connection. Nothing can be chosen before it. */
  routeId?: string | null;
  value: string | null;
  onChange: (consumerId: string | null) => void;
}

/** Picks the neighbor a new connection is read after, from the consumers of its route in walking order. */
export function AfterConsumerSelect({ routeId, value, onChange }: Props) {
  const { data: walk, isLoading } = useRouteWalk(routeId || undefined);
  const options = useMemo(
    () => (walk?.stops ?? []).map((s) => ({ value: s.id, label: [s.name, s.accountNo, s.address].filter(Boolean).join(" · ") })),
    [walk],
  );
  // Someone who closed or left the route is not on the list: the new connection then goes last.
  const shown = options.some((o) => o.value === value) ? value : null;
  return (
    <Select
      allowClear showSearch optionFilterProp="label" aria-label="After which consumer" loading={isLoading} disabled={!routeId}
      placeholder={routeId ? "Last on the route" : "Choose a route first"}
      value={shown ?? undefined} onChange={(id?: string) => onChange(id ?? null)} options={options}
    />
  );
}

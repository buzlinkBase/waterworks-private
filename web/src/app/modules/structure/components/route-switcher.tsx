import { useMemo } from "react";
import { Select } from "antd";
import { ArrowLeftOutlined, LeftOutlined, RightOutlined } from "@ant-design/icons";
import { Link, useNavigate } from "@tanstack/react-router";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { useRoutes } from "../hooks/use-structure-queries";
import { routeChoices } from "../utils/route-choices";

/** Goes back to the routes, or straight to arranging another one. */
export function RouteSwitcher({ routeId }: { routeId: string }) {
  const navigate = useNavigate();
  const { data: routes } = useRoutes();
  const { groups, count, previous, next } = useMemo(() => routeChoices(routes ?? [], routeId), [routes, routeId]);
  const go = (id: string) => void navigate({ to: "/structure/routes/$id/arrange", params: { id } });

  return (
    <div className="mb-4 flex flex-wrap items-center gap-2">
      <Link to="/structure/$tab" params={{ tab: "routes" }} className="mr-2"><ArrowLeftOutlined /> All routes</Link>
      {count > 1 && (
        <>
          <IconAction title={previous ? `Previous: ${previous.name}, ${previous.zoneName}` : "This is the first route"} icon={<LeftOutlined />} disabled={!previous} onClick={() => go(previous!.id)} />
          <Select showSearch optionFilterProp="label" className="w-72 max-w-full" aria-label="Route to arrange" placeholder="Choose a route" value={routeId} onChange={go} options={groups} />
          <IconAction title={next ? `Next: ${next.name}, ${next.zoneName}` : "This is the last route"} icon={<RightOutlined />} disabled={!next} onClick={() => go(next!.id)} />
        </>
      )}
    </div>
  );
}

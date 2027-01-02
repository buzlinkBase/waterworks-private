import { Link } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";

interface Props { consumerId: string | null; consumerName: string | null; accountNo?: string | null; assetId?: string | null; assetName: string | null; address: string | null; zoneName?: string | null }

/** Where a job or a report is, in two lines. The consumer and the asset open their pages. */
export function PlaceLines({ consumerId, consumerName, accountNo, assetId, assetName, address, zoneName }: Props) {
  const mayOpen = useHasPermission("waterworks:Consumer:View");
  const consumer = consumerName && <>{consumerName}{accountNo && ` (${accountNo})`}</>;
  return (
    <>
      {consumerId && consumer && <div>{mayOpen ? <Link to="/consumers/$id" params={{ id: consumerId }}>{consumer}</Link> : consumer}</div>}
      {assetName && <div>{assetId ? <Link to={"/maintenance/assets/$id" as never} params={{ id: assetId } as never}>{assetName}</Link> : assetName}</div>}
      <div className={consumerName || assetName ? "text-gray-500" : undefined}>{[address, zoneName].filter(Boolean).join(" · ") || (consumerName || assetName ? null : "On the map")}</div>
    </>
  );
}

export const JobLink = ({ id, children }: { id: string; children: React.ReactNode }) => <Link to={"/job-orders/$id" as never} params={{ id } as never}>{children}</Link>;
export const whoHas = (j: { crewName: string | null; technicianName: string | null }) => [j.crewName, j.technicianName].filter(Boolean).join(" · ");

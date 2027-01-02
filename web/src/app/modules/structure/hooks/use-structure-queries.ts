import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { structureApi } from "../services/structure.api";
import type { BarangayRequest, RouteRequest, ZoneRequest } from "../models/structure.model";

export const STRUCTURE_QUERY_KEY = ["waterworks", "structure"] as const;

export const useBarangays = () => useQuery({ queryKey: [...STRUCTURE_QUERY_KEY, "barangays"], queryFn: structureApi.barangays });
export const useZones = (barangayId?: string) =>
  useQuery({ queryKey: [...STRUCTURE_QUERY_KEY, "zones", barangayId ?? null], queryFn: () => structureApi.zones(barangayId) });
export const useRoutes = (zoneId?: string) =>
  useQuery({ queryKey: [...STRUCTURE_QUERY_KEY, "routes", zoneId ?? null], queryFn: () => structureApi.routes(zoneId) });

/** A saved barangay, zone or route changes the counts and the lists above it: refresh the whole structure. */
function useStructureMutation<TBody>(save: (id: string | null, body: TBody) => Promise<unknown>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string | null; body: TBody }) => save(id, body),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: STRUCTURE_QUERY_KEY }),
  });
}

export const useSaveBarangay = () => useStructureMutation<BarangayRequest>(structureApi.saveBarangay);
export const useSaveZone = () => useStructureMutation<ZoneRequest>(structureApi.saveZone);
export const useSaveRoute = () => useStructureMutation<RouteRequest>(structureApi.saveRoute);

export const useRouteWalk = (routeId?: string) =>
  useQuery({ queryKey: [...STRUCTURE_QUERY_KEY, "walk", routeId], queryFn: () => structureApi.walk(routeId!), enabled: !!routeId });

export function useArrangeRoute(routeId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (consumerIds: string[]) => structureApi.arrange(routeId, consumerIds),
    onSuccess: (walk) => {
      queryClient.setQueryData([...STRUCTURE_QUERY_KEY, "walk", routeId], walk);
      // Reading sheets, bills, notices and consumer lists all follow the walking order.
      void queryClient.invalidateQueries({ queryKey: ["waterworks"] });
    },
  });
}

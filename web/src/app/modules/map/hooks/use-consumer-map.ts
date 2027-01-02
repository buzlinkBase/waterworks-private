import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { CONSUMER_QUERY_KEY } from "@/app/modules/consumers/hooks/use-consumer-queries";
import type { LatLng } from "../models/map.model";
import { mapApi } from "../services/map.api";

/** Under the consumers' key, so a saved consumer refreshes the map. */
export const useConsumerMap = (enabled = true) => useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "map"], queryFn: mapApi.get, enabled });

/** Done once the map shows the new place. */
export function usePlaceConsumer() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, at }: { id: string; at: LatLng }) => mapApi.place(id, at),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: CONSUMER_QUERY_KEY }),
  });
}

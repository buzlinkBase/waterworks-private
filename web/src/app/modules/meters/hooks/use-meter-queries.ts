import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { meterApi } from "../services/meter.api";
import type { MeterQuery, MeterRequest, RemoveMeterRequest } from "../models/meter.model";

export const METER_QUERY_KEY = ["waterworks", "meters"] as const;

export const useMeters = (query: MeterQuery, enabled = true) =>
  useQuery({ queryKey: [...METER_QUERY_KEY, "list", query], queryFn: () => meterApi.search(query), placeholderData: keepPreviousData, enabled });

export function useSaveMeter() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string | null; body: MeterRequest }) => meterApi.save(id, body),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: METER_QUERY_KEY }),
  });
}

export function useRemoveMeter() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ assignmentId, body }: { assignmentId: string; body: RemoveMeterRequest }) => meterApi.remove(assignmentId, body),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: METER_QUERY_KEY });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "consumers"] });
    },
  });
}

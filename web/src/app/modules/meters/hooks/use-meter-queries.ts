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

/** Marks a meter faulty, or back to good (in stock) once it is repaired or was wrongly called faulty. */
export function useSetMeterCondition() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, defective, reason }: { id: string; defective: boolean; reason: string }) => meterApi.setCondition(id, defective, reason),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: METER_QUERY_KEY }),
  });
}

/** Who marked a meter faulty or good, when and why, newest first. Loads only while the history is open. */
export const useMeterHistory = (id: string | undefined) =>
  useQuery({ queryKey: [...METER_QUERY_KEY, "history", id], queryFn: () => meterApi.history(id!), enabled: !!id });

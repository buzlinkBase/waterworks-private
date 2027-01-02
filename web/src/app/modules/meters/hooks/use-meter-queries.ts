import { useState } from "react";
import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { meterApi } from "../services/meter.api";
import type { CorrectInstallationRequest, MeterQuery, MeterRequest, RemoveMeterRequest } from "../models/meter.model";

export const METER_QUERY_KEY = ["waterworks", "meters"] as const;

export const useMeters = (query: MeterQuery, enabled = true) =>
  useQuery({ queryKey: [...METER_QUERY_KEY, "list", query], queryFn: () => meterApi.search(query), placeholderData: keepPreviousData, enabled });

/** The meters that can go on a consumer now (working, not on anyone), as choices for a select. Typing searches all of them. */
export function useFreeMeters(open: boolean) {
  const [search, setSearch] = useState("");
  const { data, isLoading } = useMeters({ free: true, search: search || undefined, page: 1, pageSize: 100 }, open);
  const options = (data?.items ?? []).map((m) => ({ value: m.id, label: [m.meterNo, m.size, m.brandName].filter(Boolean).join(" · ") }));
  // Choosing one clears the select's search box: keep the found list, so the chosen meter still shows its number.
  return { options, isLoading, none: !isLoading && !search && options.length === 0, onSearch: (text: string) => { if (text) setSearch(text); }, reset: () => setSearch("") };
}

export function useSaveMeter() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string | null; body: MeterRequest }) => meterApi.save(id, body),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: METER_QUERY_KEY }),
  });
}

/** What taking the meter off would charge. Asked fresh each time: a new reading or bill changes it. */
export const useRemoveMeterPreview = (assignmentId: string | null, on: string | null, reading: number | null, enabled: boolean) =>
  useQuery({ queryKey: [...METER_QUERY_KEY, "remove-preview", assignmentId, on, reading], queryFn: () => meterApi.removePreview(assignmentId!, on, reading), enabled: enabled && !!assignmentId, retry: false, staleTime: 0, gcTime: 0 });

/** Corrects the date a meter was installed and the reading it started from. Readings not approved yet are worked out again. */
export function useCorrectInstallation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ assignmentId, body }: { assignmentId: string; body: CorrectInstallationRequest }) => meterApi.correctInstallation(assignmentId, body),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "readings"] });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "consumers"] });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "applications"] });
    },
  });
}

export function useRemoveMeter() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ assignmentId, body }: { assignmentId: string; body: RemoveMeterRequest }) => meterApi.remove(assignmentId, body),
    onSuccess: () => {
      // Readings no bill had used yet are settled by the charge.
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "readings"] });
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

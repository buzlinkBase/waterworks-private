import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { readingApi } from "../services/reading.api";
import type { CaptureEntry, ReadingQuery } from "../models/reading.model";

export const READING_QUERY_KEY = ["waterworks", "readings"] as const;

export const useReadingPeriods = () => useQuery({ queryKey: [...READING_QUERY_KEY, "periods"], queryFn: readingApi.periods });
export const useReadingRoutes = () => useQuery({ queryKey: [...READING_QUERY_KEY, "routes"], queryFn: readingApi.routes });

export const useSheet = (periodId?: string, routeId?: string) =>
  useQuery({ queryKey: [...READING_QUERY_KEY, "sheet", periodId, routeId], queryFn: () => readingApi.sheet(periodId!, routeId!), enabled: !!periodId && !!routeId });

/** Consumers on any route. The last answer stays on screen while the next one loads. */
export const useFindToRead = (periodId: string | undefined, search: string) =>
  useQuery({ queryKey: [...READING_QUERY_KEY, "find", periodId, search], queryFn: () => readingApi.find(periodId!, search), enabled: !!periodId && !!search, placeholderData: keepPreviousData });

export const useReadings = (query: ReadingQuery) =>
  useQuery({ queryKey: [...READING_QUERY_KEY, "list", query], queryFn: () => readingApi.search(query), placeholderData: keepPreviousData });

/**
 * The sheet keeps its own row state while someone types, so saving does not refetch it row by row. Every loaded sheet and
 * search is only marked old: the next one opened is loaded again, with what was saved elsewhere.
 */
export function useCapture(periodId: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (entries: CaptureEntry[]) => readingApi.capture(periodId, entries),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: READING_QUERY_KEY, refetchType: "none" }),
  });
}

export function useReview() {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: READING_QUERY_KEY });
  return {
    approve: useMutation({ mutationFn: (ids: string[]) => readingApi.approve(ids), onSuccess: refresh }),
    reject: useMutation({ mutationFn: ({ ids, reason }: { ids: string[]; reason: string }) => readingApi.reject(ids, reason), onSuccess: refresh }),
  };
}

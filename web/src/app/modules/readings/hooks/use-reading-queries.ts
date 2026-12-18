import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { readingApi } from "../services/reading.api";
import type { CaptureEntry, ReadingQuery } from "../models/reading.model";

export const READING_QUERY_KEY = ["waterworks", "readings"] as const;

export const useReadingPeriods = () => useQuery({ queryKey: [...READING_QUERY_KEY, "periods"], queryFn: readingApi.periods });
export const useReadingRoutes = () => useQuery({ queryKey: [...READING_QUERY_KEY, "routes"], queryFn: readingApi.routes });

export const useSheet = (periodId?: string, routeId?: string) =>
  useQuery({ queryKey: [...READING_QUERY_KEY, "sheet", periodId, routeId], queryFn: () => readingApi.sheet(periodId!, routeId!), enabled: !!periodId && !!routeId });

export const useReadings = (query: ReadingQuery) =>
  useQuery({ queryKey: [...READING_QUERY_KEY, "list", query], queryFn: () => readingApi.search(query), placeholderData: keepPreviousData });

/** The sheet keeps its own row state while someone types, so saving does not refetch it row by row. */
export const useCapture = (periodId: string) => useMutation({ mutationFn: (entries: CaptureEntry[]) => readingApi.capture(periodId, entries) });

export function useReview() {
  const queryClient = useQueryClient();
  const refresh = () => queryClient.invalidateQueries({ queryKey: READING_QUERY_KEY });
  return {
    approve: useMutation({ mutationFn: (ids: string[]) => readingApi.approve(ids), onSuccess: refresh }),
    reject: useMutation({ mutationFn: ({ ids, reason }: { ids: string[]; reason: string }) => readingApi.reject(ids, reason), onSuccess: refresh }),
  };
}

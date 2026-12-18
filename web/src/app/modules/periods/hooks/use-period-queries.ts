import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { periodApi } from "../services/period.api";
import type { ScheduleRequest } from "../models/period.model";

export const PERIOD_QUERY_KEY = ["waterworks", "periods"] as const;

export const usePeriods = () => useQuery({ queryKey: [...PERIOD_QUERY_KEY, "list"], queryFn: periodApi.list });
export const usePeriod = (id: string | undefined) => useQuery({ queryKey: [...PERIOD_QUERY_KEY, "detail", id], queryFn: () => periodApi.get(id!), enabled: !!id });

function usePeriodMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: run, onSuccess: () => queryClient.invalidateQueries({ queryKey: PERIOD_QUERY_KEY }) });
}

export const useCreatePeriod = () => usePeriodMutation(({ year, month }: { year: number; month: number }) => periodApi.create(year, month));
export const useSaveSchedule = (periodId: string) => usePeriodMutation((body: ScheduleRequest) => periodApi.saveSchedule(periodId, body));
export const useCopyForward = (periodId: string) => usePeriodMutation(() => periodApi.copyForward(periodId));
export const useSetLocked = (periodId: string) => usePeriodMutation((v: { locked: boolean; reason?: string }) => periodApi.setLocked(periodId, v.locked, v.reason));

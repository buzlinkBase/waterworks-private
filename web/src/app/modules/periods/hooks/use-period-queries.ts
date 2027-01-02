import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { periodApi } from "../services/period.api";
import type { CreatePeriodRequest, LockRequest, ScheduleRequest } from "../models/period.model";

export const PERIOD_QUERY_KEY = ["waterworks", "periods"] as const;

export const usePeriods = () => useQuery({ queryKey: [...PERIOD_QUERY_KEY, "list"], queryFn: periodApi.list });
export const usePeriod = (id: string | undefined) => useQuery({ queryKey: [...PERIOD_QUERY_KEY, "detail", id], queryFn: () => periodApi.get(id!), enabled: !!id });

function usePeriodMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: run, onSuccess: () => queryClient.invalidateQueries({ queryKey: PERIOD_QUERY_KEY }) });
}

export const useCreatePeriod = () => usePeriodMutation((body: CreatePeriodRequest) => periodApi.create(body));
/** Other screens list the months too (readings, production, billing), so everything is read again. */
export const useRemovePeriod = () => {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: (id: string) => periodApi.remove(id), onSuccess: () => queryClient.invalidateQueries({ queryKey: ["waterworks"] }) });
};
export const useSaveSchedule = (periodId: string) => usePeriodMutation((body: ScheduleRequest) => periodApi.saveSchedule(periodId, body));
export const useCopyForward = (periodId: string) => usePeriodMutation(() => periodApi.copyForward(periodId));
export const useLockPeriod = (periodId: string) => usePeriodMutation((body: LockRequest) => periodApi.lock(periodId, body));
export const useUnlockPeriod = (periodId: string) => usePeriodMutation((reason: string) => periodApi.unlock(periodId, reason));
/** Always read again when asked for: readings and bills change it, and the month is locked on what it says. */
export const useUnbilled = (periodId: string, enabled: boolean) =>
  useQuery({ queryKey: [...PERIOD_QUERY_KEY, "unbilled", periodId], queryFn: () => periodApi.unbilled(periodId), enabled, staleTime: 0, gcTime: 0 });

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { rateApi } from "../services/rate.api";
import type { CalculationRequest, RateSetRequest } from "../models/rate.model";

export const RATE_QUERY_KEY = ["waterworks", "rates"] as const;

export const useRateSets = () => useQuery({ queryKey: [...RATE_QUERY_KEY, "list"], queryFn: rateApi.list });
export const useRateSet = (id: string | undefined) => useQuery({ queryKey: [...RATE_QUERY_KEY, "detail", id], queryFn: () => rateApi.get(id!), enabled: !!id });

export function useSaveRateSet(id?: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (body: RateSetRequest) => rateApi.save(id ?? null, body),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: RATE_QUERY_KEY }),
  });
}

export const useCalculate = (id: string) => useMutation({ mutationFn: (body: CalculationRequest) => rateApi.calculate(id, body) });

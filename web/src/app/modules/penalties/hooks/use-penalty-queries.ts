import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { penaltyApi } from "../services/penalty.api";
import type { PenaltyRule } from "../models/penalty.model";

const KEY = ["waterworks", "penalties"] as const;

export const usePenaltyRule = () => useQuery({ queryKey: KEY, queryFn: penaltyApi.rule });
export const useSavePenaltyRule = () => {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: (body: PenaltyRule) => penaltyApi.save(body), onSuccess: (rule) => queryClient.setQueryData(KEY, rule) });
};

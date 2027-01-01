import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { adjustmentApi } from "../services/adjustment.api";
import type { AdjustmentQuery, AdjustmentRequest } from "../models/adjustment.model";

const KEY = ["waterworks", "adjustments"] as const;

export const useAdjustments = (query: AdjustmentQuery) =>
  useQuery({ queryKey: [...KEY, "list", query], queryFn: () => adjustmentApi.search(query), placeholderData: keepPreviousData });
export const useBillOptions = (consumerId: string | null) =>
  useQuery({ queryKey: [...KEY, "bills", consumerId], queryFn: () => adjustmentApi.bills(consumerId!), enabled: !!consumerId });

function useAdjustmentMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: KEY });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "consumers"] }); // an approval moves a balance
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "disputes"] }); // a decided memo settles or reopens its dispute
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "applications"] }); // a connection fee waiver closes the fees
    },
  });
}

export const useRequestAdjustment = () => useAdjustmentMutation((body: AdjustmentRequest) => adjustmentApi.request(body));
export const useApproveAdjustment = () => useAdjustmentMutation((v: { id: string; note: string | null }) => adjustmentApi.approve(v.id, v.note));
export const useRejectAdjustment = () => useAdjustmentMutation((v: { id: string; reason: string }) => adjustmentApi.reject(v.id, v.reason));
export const useCancelAdjustment = () => useAdjustmentMutation((id: string) => adjustmentApi.cancel(id));

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { disconnectionApi } from "../services/disconnection.api";
import type { OrderQuery, Rules } from "../models/disconnection.model";

const KEY = ["waterworks", "disconnections"] as const;

export const useCandidates = (enabled: boolean) => useQuery({ queryKey: [...KEY, "candidates"], queryFn: disconnectionApi.candidates, enabled });
export const useOrders = (query: OrderQuery) => useQuery({ queryKey: [...KEY, "orders", query], queryFn: () => disconnectionApi.orders(query), placeholderData: keepPreviousData });
export const useRules = () => useQuery({ queryKey: [...KEY, "rules"], queryFn: disconnectionApi.rules });

function useDisconnectionMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: KEY });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "consumers"] });
    },
  });
}

export const useSaveRules = () => useDisconnectionMutation((body: Rules) => disconnectionApi.saveRules(body));
export const useCreateOrders = () => useDisconnectionMutation((v: { ids: string[]; notes: string | null }) => disconnectionApi.create(v.ids, v.notes));
export const useApproveOrder = () => useDisconnectionMutation((v: { id: string; note: string | null }) => disconnectionApi.approve(v.id, v.note));
export const useRejectOrder = () => useDisconnectionMutation((v: { id: string; reason: string }) => disconnectionApi.reject(v.id, v.reason));
export const useCancelOrder = () => useDisconnectionMutation((id: string) => disconnectionApi.cancel(id));
export const useDisconnect = () => useDisconnectionMutation((v: { id: string; on: string | null; finalReading: number | null }) => disconnectionApi.disconnect(v.id, v));
export const useRequestReconnection = () => useDisconnectionMutation((id: string) => disconnectionApi.requestReconnection(id));
export const useReconnect = () => useDisconnectionMutation((v: { id: string; on: string | null }) => disconnectionApi.reconnect(v.id, v.on));

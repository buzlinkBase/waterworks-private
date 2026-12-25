import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { disconnectionApi } from "../services/disconnection.api";
import type { DisconnectBody, DisconnectionReason, OrderQuery, Rules, VisitResult } from "../models/disconnection.model";

const KEY = ["waterworks", "disconnections"] as const;

export const useCandidates = (enabled: boolean) => useQuery({ queryKey: [...KEY, "candidates"], queryFn: disconnectionApi.candidates, enabled });
export const useOrders = (query: OrderQuery) => useQuery({ queryKey: [...KEY, "orders", query], queryFn: () => disconnectionApi.orders(query), placeholderData: keepPreviousData });
export const useNotices = () => useQuery({ queryKey: [...KEY, "notices"], queryFn: disconnectionApi.notices });
export const useFinalCharge = (id: string, on: string | null, reading: number | null, enabled: boolean) =>
  useQuery({ queryKey: [...KEY, "final-charge", id, on, reading], queryFn: () => disconnectionApi.finalCharge(id, on, reading), enabled, retry: false, gcTime: 0 });
export const useRules = () => useQuery({ queryKey: [...KEY, "rules"], queryFn: disconnectionApi.rules });

function useDisconnectionMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: KEY });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "consumers"] });
      // A cut takes back unbilled readings and drafts.
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "readings"] });
    },
  });
}

export const useSaveRules = () => useDisconnectionMutation((body: Rules) => disconnectionApi.saveRules(body));
export const useCreateOrders = () => useDisconnectionMutation((v: { ids: string[]; notes: string | null }) => disconnectionApi.create(v.ids, v.notes));
export const useApproveOrder = () => useDisconnectionMutation((v: { id: string; note: string | null }) => disconnectionApi.approve(v.id, v.note));
export const useRejectOrder = () => useDisconnectionMutation((v: { id: string; reason: string }) => disconnectionApi.reject(v.id, v.reason));
export const useCancelOrder = () => useDisconnectionMutation((id: string) => disconnectionApi.cancel(id));
export const useDisconnect = () => useDisconnectionMutation(({ id, ...body }: { id: string } & DisconnectBody) => disconnectionApi.disconnect(id, body));
export const useRecordVisit = () => useDisconnectionMutation(({ id, ...body }: { id: string; on: string | null; result: VisitResult; note: string | null }) => disconnectionApi.visit(id, body));
export const useUndoReconnection = () => useDisconnectionMutation((id: string) => disconnectionApi.undoReconnection(id));
export const useCreateForConsumer = () => useDisconnectionMutation((v: { consumerId: string; reason: DisconnectionReason; notes: string | null }) => disconnectionApi.createFor(v.consumerId, v.reason, v.notes));
export const useRequestReconnectionFor = () => useDisconnectionMutation((consumerId: string) => disconnectionApi.requestReconnectionFor(consumerId));
export const useRequestReconnection = () => useDisconnectionMutation((id: string) => disconnectionApi.requestReconnection(id));
export const useReconnect = () => useDisconnectionMutation((v: { id: string; on: string | null }) => disconnectionApi.reconnect(v.id, v.on));

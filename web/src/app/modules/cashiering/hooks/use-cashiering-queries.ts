import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { cashieringApi } from "../services/cashiering.api";
import type { PaymentQuery, ReceiveRequest } from "../models/cashiering.model";

export const CASHIERING_KEY = ["waterworks", "cashiering"] as const;

export const useChannels = () => useQuery({ queryKey: [...CASHIERING_KEY, "channels"], queryFn: cashieringApi.channels, staleTime: 5 * 60_000 });
export const useMySession = () => useQuery({ queryKey: [...CASHIERING_KEY, "session"], queryFn: cashieringApi.session });
export const useSessions = (from?: string, to?: string) =>
  useQuery({ queryKey: [...CASHIERING_KEY, "sessions", from, to], queryFn: () => cashieringApi.sessions(from, to) });
/** The first matches of a search or, with `all`, one page of every consumer, which the search narrows. */
export const useLookup = (search: string, all: boolean, page: number) =>
  useQuery({
    queryKey: [...CASHIERING_KEY, "lookup", search, all, page],
    queryFn: async () => {
      if (all) return cashieringApi.consumers(search, page);
      const items = await cashieringApi.lookup(search);
      return { items, total: items.length, page: 1, pageSize: items.length };
    },
    enabled: all || search.trim().length >= 2, placeholderData: keepPreviousData,
  });
export const useDue = (consumerId: string | null) =>
  useQuery({ queryKey: [...CASHIERING_KEY, "due", consumerId], queryFn: () => cashieringApi.due(consumerId!), enabled: !!consumerId });
export const usePayments = (query: PaymentQuery) =>
  useQuery({ queryKey: [...CASHIERING_KEY, "payments", query], queryFn: () => cashieringApi.payments(query), placeholderData: keepPreviousData });
export const useCollections = (from: string, to: string) =>
  useQuery({ queryKey: [...CASHIERING_KEY, "collections", from, to], queryFn: () => cashieringApi.collections(from, to) });

/** Money moves the session, the consumer's balance and every list: refresh them all after a change. */
function useCashierMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CASHIERING_KEY });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "consumers"] });
    },
  });
}

export const useOpenSession = () => useCashierMutation((openingFloat: number) => cashieringApi.open(openingFloat));
export const useCloseSession = () => useCashierMutation((v: { countedCash: number; notes: string | null }) => cashieringApi.close(v.countedCash, v.notes));
export const useReceive = () => useCashierMutation((body: ReceiveRequest) => cashieringApi.receive(body));
export const useReverse = () => useCashierMutation((v: { id: string; reason: string }) => cashieringApi.reverse(v.id, v.reason));
export const useUndoReversal = () => useCashierMutation((v: { id: string; reason: string }) => cashieringApi.undoReversal(v.id, v.reason));

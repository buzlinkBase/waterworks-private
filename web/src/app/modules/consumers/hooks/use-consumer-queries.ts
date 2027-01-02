import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { consumerApi } from "../services/consumer.api";
import type { AssignMeterRequest, CloseAccountRequest, ConsumerQuery, ConsumerRequest, LedgerQuery, OpeningBalanceRequest } from "../models/consumer.model";

export const CONSUMER_QUERY_KEY = ["waterworks", "consumers"] as const;

export const useConsumers = (query: ConsumerQuery, options?: { enabled?: boolean }) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "list", query], queryFn: () => consumerApi.search(query), placeholderData: keepPreviousData, enabled: options?.enabled ?? true });

export const useConsumer = (id: string | undefined) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "detail", id], queryFn: () => consumerApi.get(id!), enabled: !!id });

export const useConsumerLedger = (id: string, query: LedgerQuery) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "ledger", id, query], queryFn: () => consumerApi.ledger(id, query), placeholderData: keepPreviousData });

/** Loads one consumer when it is chosen, to copy its details into a form. */
export function useLoadConsumer() {
  const queryClient = useQueryClient();
  return (id: string) => queryClient.fetchQuery({ queryKey: [...CONSUMER_QUERY_KEY, "detail", id], queryFn: () => consumerApi.get(id) });
}

export function useSaveConsumer(id?: string) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (body: ConsumerRequest) => (id ? consumerApi.update(id, body) : consumerApi.create(body)),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: CONSUMER_QUERY_KEY }),
  });
}

/** Money and meters change what the 360 view and the lists show. */
function useConsumerAction<TBody>(run: (id: string, body: TBody) => Promise<unknown>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string; body: TBody }) => run(id, body),
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: CONSUMER_QUERY_KEY });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "meters"] });
      // Closing settles the readings no bill had used yet.
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "readings"] });
    },
  });
}

export const useAddOpeningBalance = () => useConsumerAction<OpeningBalanceRequest>(consumerApi.openingBalance);
export const useAssignMeter = () => useConsumerAction<AssignMeterRequest>(consumerApi.assignMeter);

export const useLinkConnection = () => useConsumerAction<string>(consumerApi.linkConnection);
export const useUnlinkConnection = () => useConsumerAction<void>(consumerApi.unlinkConnection);

/** Asked fresh each time: a payment, a bill or a reading changes it. */
export const useClosurePreview = (id: string | undefined, on: string | null, reading: number | null, enabled: boolean) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "closure-preview", id, on, reading], queryFn: () => consumerApi.closurePreview(id!, on, reading), enabled: !!id && enabled, retry: false, staleTime: 0, gcTime: 0 });

export const useClosure = (id: string | undefined, enabled: boolean) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "closure", id], queryFn: () => consumerApi.closure(id!), enabled: !!id && enabled });

export const useConsumerActivity = (id: string | undefined) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "activity", id], queryFn: () => consumerApi.activity(id!), enabled: !!id });

export const useCloseAccount = () => useConsumerAction<CloseAccountRequest>(consumerApi.close);

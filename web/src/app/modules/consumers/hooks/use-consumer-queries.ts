import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { consumerApi } from "../services/consumer.api";
import type { AssignMeterRequest, CloseAccountRequest, ConsumerQuery, ConsumerRequest, OpeningBalanceRequest } from "../models/consumer.model";

export const CONSUMER_QUERY_KEY = ["waterworks", "consumers"] as const;

export const useConsumers = (query: ConsumerQuery, options?: { enabled?: boolean }) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "list", query], queryFn: () => consumerApi.search(query), placeholderData: keepPreviousData, enabled: options?.enabled ?? true });

export const useConsumer = (id: string | undefined) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "detail", id], queryFn: () => consumerApi.get(id!), enabled: !!id });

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
    },
  });
}

export const useAddOpeningBalance = () => useConsumerAction<OpeningBalanceRequest>(consumerApi.openingBalance);
export const useAssignMeter = () => useConsumerAction<AssignMeterRequest>(consumerApi.assignMeter);

export const useClosurePreview = (id: string | undefined, enabled: boolean) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "closure-preview", id], queryFn: () => consumerApi.closurePreview(id!), enabled: !!id && enabled, gcTime: 0 });

export const useClosure = (id: string | undefined, enabled: boolean) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "closure", id], queryFn: () => consumerApi.closure(id!), enabled: !!id && enabled });

export const useConsumerActivity = (id: string | undefined) =>
  useQuery({ queryKey: [...CONSUMER_QUERY_KEY, "activity", id], queryFn: () => consumerApi.activity(id!), enabled: !!id });

export const useCloseAccount = () => useConsumerAction<CloseAccountRequest>(consumerApi.close);

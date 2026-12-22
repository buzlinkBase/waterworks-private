import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { consumerChargeApi } from "../services/consumer-charge.api";
import type { ConsumerChargeRequest } from "../models/consumer-charge.model";

const KEY = ["waterworks", "consumer-charges"] as const;

export const useConsumerCharges = (consumerId: string | undefined) =>
  useQuery({ queryKey: [...KEY, consumerId], queryFn: () => consumerChargeApi.list(consumerId!), enabled: !!consumerId });

export function useSaveConsumerCharge() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string | null; body: ConsumerChargeRequest }) => consumerChargeApi.save(id, body),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

export function useSetConsumerChargeActive() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, isActive }: { id: string; isActive: boolean }) => consumerChargeApi.setActive(id, isActive),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: KEY }),
  });
}

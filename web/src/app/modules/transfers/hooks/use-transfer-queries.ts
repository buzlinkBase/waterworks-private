import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { transferApi } from "../services/transfer.api";
import type { MoveRequest, TransferInspectRequest, TransferQuery, TransferRequest, TransferRules } from "../models/transfer.model";

const KEY = ["waterworks", "transfers"] as const;

export const useTransfers = (query: TransferQuery) =>
  useQuery({ queryKey: [...KEY, "list", query], queryFn: () => transferApi.search(query), placeholderData: keepPreviousData });
export const useTransferRules = () => useQuery({ queryKey: [...KEY, "rules"], queryFn: transferApi.rules });
/** Asked fresh each time: payments change what is owed. */
export const useTransferCheck = (consumerId: string | null) =>
  useQuery({ queryKey: [...KEY, "check", consumerId], queryFn: () => transferApi.check(consumerId!), enabled: !!consumerId, staleTime: 0, gcTime: 0 });
export const useMovePreview = (id: string, on: string | null, reading: number | null, otherMeter: boolean, enabled: boolean) =>
  useQuery({ queryKey: [...KEY, "move-preview", id, on, reading, otherMeter], queryFn: () => transferApi.movePreview(id, on, reading, otherMeter), enabled, retry: false, staleTime: 0, gcTime: 0 });

function useTransferMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      // A move changes the address, the route's list and maybe the meter.
      for (const area of ["transfers", "consumers", "meters", "readings", "approvals"]) void queryClient.invalidateQueries({ queryKey: ["waterworks", area] });
    },
  });
}

export const useSaveTransferRules = () => useTransferMutation((body: TransferRules) => transferApi.saveRules(body));
export const useRequestTransfer = () => useTransferMutation((body: TransferRequest) => transferApi.request(body));
export const useSaveTransferDocuments = () => useTransferMutation((v: { id: string; documents: string[] }) => transferApi.saveDocuments(v.id, v.documents));
export const useInspectTransfer = () => useTransferMutation((v: { id: string; body: TransferInspectRequest }) => transferApi.inspect(v.id, v.body));
export const useApproveTransfer = () => useTransferMutation((v: { id: string; note: string | null }) => transferApi.approve(v.id, v.note));
export const useRejectTransfer = () => useTransferMutation((v: { id: string; reason: string }) => transferApi.reject(v.id, v.reason));
export const useCancelTransfer = () => useTransferMutation((id: string) => transferApi.cancel(id));
export const useMoveTransfer = () => useTransferMutation((v: { id: string; body: MoveRequest }) => transferApi.move(v.id, v.body));

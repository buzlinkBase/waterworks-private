import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "disputes");

export interface Dispute {
  id: string; billNumber: string; consumerId: string; accountNo: string; consumerName: string; billAmount: number; reason: string;
  status: "Open" | "Resolved" | "Withdrawn"; raisedBy: string; raisedAt: string; closedBy: string | null; closedAt: string | null; outcome: string | null;
}
export interface DisputeRules { holdPenalty: boolean; holdDisconnection: boolean }

const KEY = ["waterworks", "disputes"] as const;

export const useDisputes = (openOnly: boolean) =>
  useQuery({ queryKey: [...KEY, "list", openOnly], queryFn: () => httpClient.getUnwrapped<Dispute[]>(ENDPOINT, { params: { openOnly } }) });
export const useDisputeRules = (enabled: boolean) =>
  useQuery({ queryKey: [...KEY, "rules"], queryFn: () => httpClient.getUnwrapped<DisputeRules>(`${ENDPOINT}/rules`), enabled });

function useAction<T>(run: (body: T) => Promise<unknown>) {
  const client = useQueryClient();
  return useMutation({ mutationFn: run, onSuccess: () => client.invalidateQueries({ queryKey: KEY }) });
}
export const useRaiseDispute = () => useAction((b: { billNumber: string; reason: string }) => httpClient.postUnwrapped(ENDPOINT, b));
export const useCloseDispute = () => useAction((b: { id: string; outcome: string; withdrawn: boolean }) => httpClient.postUnwrapped(`${ENDPOINT}/${b.id}/close`, { outcome: b.outcome, withdrawn: b.withdrawn }));
export const useSaveDisputeRules = () => useAction((b: DisputeRules) => httpClient.putUnwrapped(`${ENDPOINT}/rules`, b));

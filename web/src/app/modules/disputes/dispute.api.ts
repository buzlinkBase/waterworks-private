import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import httpClient from "@onepunch/core/http/http-client";
import type { AdjustmentStatus, MemoKind } from "@/app/modules/adjustments/models/adjustment.model";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "disputes");

/** The memo asked for to settle a dispute; numbered once approved. */
export interface DisputeMemo { id: string; kind: MemoKind; amount: number; status: AdjustmentStatus; memoNumber: string | null; decisionReason: string | null }
export interface Dispute {
  id: string; billId: string; billNumber: string; consumerId: string; accountNo: string; consumerName: string; billAmount: number; reason: string;
  status: "Open" | "Resolved" | "Withdrawn"; raisedBy: string; raisedAt: string; closedBy: string | null; closedAt: string | null; outcome: string | null;
  /** The bill's own charges (no previous balance), with its approved memos counted. */
  correctedCharges: number; memo: DisputeMemo | null;
}
/** A posted bill to choose from when recording a dispute. */
export interface DisputableBill { id: string; billNumber: string; accountNo: string; consumerName: string; periodName: string; totalDue: number; disputed: boolean }
export interface DisputeRules { holdPenalty: boolean; holdDisconnection: boolean }

const KEY = ["waterworks", "disputes"] as const;

export const useDisputes = (openOnly: boolean) =>
  useQuery({ queryKey: [...KEY, "list", openOnly], queryFn: () => httpClient.getUnwrapped<Dispute[]>(ENDPOINT, { params: { openOnly } }) });
export const useDisputableBills = (search: string) =>
  useQuery({ queryKey: [...KEY, "bills", search], queryFn: () => httpClient.getUnwrapped<DisputableBill[]>(`${ENDPOINT}/bills`, { params: { search: search || undefined } }), placeholderData: keepPreviousData });
export const useDisputeRules = () =>
  useQuery({ queryKey: [...KEY, "rules"], queryFn: () => httpClient.getUnwrapped<DisputeRules>(`${ENDPOINT}/rules`) });

function useAction<T>(run: (body: T) => Promise<unknown>) {
  const client = useQueryClient();
  return useMutation({ mutationFn: run, onSuccess: () => {
    void client.invalidateQueries({ queryKey: KEY });
    void client.invalidateQueries({ queryKey: ["waterworks", "adjustments"] }); // a correction is a memo
  } });
}
export const useRaiseDispute = () => useAction((b: { billId: string; reason: string }) => httpClient.postUnwrapped(ENDPOINT, b));
export const useCloseDispute = () => useAction((b: { id: string; outcome: string; withdrawn: boolean }) => httpClient.postUnwrapped(`${ENDPOINT}/${b.id}/close`, { outcome: b.outcome, withdrawn: b.withdrawn }));
export const useCorrectDispute = () => useAction((b: { id: string; kind: MemoKind; correctAmount: number; reason: string }) => httpClient.postUnwrapped(`${ENDPOINT}/${b.id}/correct`, { kind: b.kind, correctAmount: b.correctAmount, reason: b.reason }));
export const useSaveDisputeRules = () => useAction((b: DisputeRules) => httpClient.putUnwrapped(`${ENDPOINT}/rules`, b));

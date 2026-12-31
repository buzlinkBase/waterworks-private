import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { billingApi } from "../services/billing.api";
import type { BillQuery, BillSettings, CatchUpRules, GenerateRequest } from "../models/billing.model";

export const BILLING_QUERY_KEY = ["waterworks", "billing"] as const;

export const useBoard = (periodId?: string) =>
  useQuery({ queryKey: [...BILLING_QUERY_KEY, "board", periodId], queryFn: () => billingApi.board(periodId!), enabled: !!periodId });
export const useRuns = (periodId?: string) => useQuery({ queryKey: [...BILLING_QUERY_KEY, "runs", periodId ?? null], queryFn: () => billingApi.runs(periodId) });
export const useRun = (id: string) => useQuery({ queryKey: [...BILLING_QUERY_KEY, "run", id], queryFn: () => billingApi.run(id) });
export const useRunBills = (runId: string, query: BillQuery) =>
  useQuery({ queryKey: [...BILLING_QUERY_KEY, "bills", runId, query], queryFn: () => billingApi.bills(runId, query), placeholderData: keepPreviousData });
export const useRunExceptions = (runId: string) => useQuery({ queryKey: [...BILLING_QUERY_KEY, "exceptions", runId], queryFn: () => billingApi.exceptions(runId) });
export const useBill = (id: string | null) => useQuery({ queryKey: [...BILLING_QUERY_KEY, "bill", id], queryFn: () => billingApi.bill(id!), enabled: !!id });

/** Bills, the ledger and the board all move together: refresh the lot after any change. */
function useBillingMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: BILLING_QUERY_KEY });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "consumers"] });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "rates"] });
    },
  });
}

export const useGenerate = () => useBillingMutation((body: GenerateRequest) => billingApi.generate(body));
export const usePost = () => useBillingMutation((runId: string) => billingApi.post(runId));
export const useRelease = () => useBillingMutation((runId: string) => billingApi.release(runId));
export const useRemoveRun = () => useBillingMutation(({ runId, reason }: { runId: string; reason: string | null }) => billingApi.remove(runId, reason));
export const useRemoveBill = () => useBillingMutation(({ billId, reason }: { billId: string; reason: string | null }) => billingApi.removeBill(billId, reason));

export const useCatchUpRules = () => useQuery({ queryKey: [...BILLING_QUERY_KEY, "catch-up-rules"], queryFn: billingApi.catchUpRules });
export const useSaveCatchUpRules = () => useBillingMutation((body: CatchUpRules) => billingApi.saveCatchUpRules(body));

export const useBillSettings = () => useQuery({ queryKey: [...BILLING_QUERY_KEY, "settings"], queryFn: billingApi.settings });
export const useSaveBillSettings = () => useBillingMutation((body: BillSettings) => billingApi.saveSettings(body));

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { approvalApi } from "../services/approval.api";
import type { ApprovalRules, DelegationRequest, WorkflowRequest } from "../models/approval.model";

const KEY = ["waterworks", "approvals"] as const;

export const useInbox = (all: boolean) => useQuery({ queryKey: [...KEY, "inbox", all], queryFn: () => approvalApi.inbox(all), refetchInterval: 60_000 });
export const useApprovalRules = () => useQuery({ queryKey: [...KEY, "rules"], queryFn: approvalApi.rules });
export const useApprovalOptions = (enabled = true) => useQuery({ queryKey: [...KEY, "options"], queryFn: approvalApi.options, enabled });
export const useWorkflows = () => useQuery({ queryKey: [...KEY, "workflows"], queryFn: approvalApi.workflows });
export const useDelegations = () => useQuery({ queryKey: [...KEY, "delegations"], queryFn: approvalApi.delegations });

function useApprovalMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: run, onSuccess: () => void queryClient.invalidateQueries({ queryKey: KEY }) });
}

export const useSaveApprovalRules = () => useApprovalMutation((body: ApprovalRules) => approvalApi.saveRules(body));
export const useReassign = () => useApprovalMutation((v: { type: string; id: string; userId: string; note: string | null }) => approvalApi.reassign(v.type, v.id, v.userId, v.note));
export const useSaveWorkflow = () =>
  useApprovalMutation((v: { id: string | null; body: WorkflowRequest }) => (v.id ? approvalApi.updateWorkflow(v.id, v.body) : approvalApi.createWorkflow(v.body)));
export const useSetWorkflowActive = () => useApprovalMutation((v: { id: string; isActive: boolean }) => approvalApi.setWorkflowActive(v.id, v.isActive));
export const useDeleteWorkflow = () => useApprovalMutation((id: string) => approvalApi.deleteWorkflow(id));
export const useDelegate = () => useApprovalMutation((body: DelegationRequest) => approvalApi.delegate(body));
export const useRemoveDelegation = () => useApprovalMutation((id: string) => approvalApi.removeDelegation(id));

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { approvalApi } from "../services/approval.api";
import type { ApprovalRules } from "../models/approval.model";

export const useInbox = () => useQuery({ queryKey: ["waterworks", "approvals", "inbox"], queryFn: approvalApi.inbox, refetchInterval: 60_000 });
export const useApprovalRules = () => useQuery({ queryKey: ["waterworks", "approvals", "rules"], queryFn: approvalApi.rules });
export const useSaveApprovalRules = () => {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: (body: ApprovalRules) => approvalApi.saveRules(body), onSuccess: (rules) => queryClient.setQueryData(["waterworks", "approvals", "rules"], rules) });
};

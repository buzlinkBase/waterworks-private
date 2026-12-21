import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { ApprovalInbox, ApprovalOptions, ApprovalRules, Delegation, DelegationRequest, Workflow, WorkflowRequest } from "../models/approval.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "approvals");

export const approvalApi = {
  inbox: (all: boolean) => httpClient.getUnwrapped<ApprovalInbox>(`${ENDPOINT}/inbox`, { params: { all } }),
  reassign: (type: string, id: string, userId: string, note: string | null) => httpClient.postUnwrapped<void>(`${ENDPOINT}/${type}/${id}/reassign`, { userId, note }),
  rules: () => httpClient.getUnwrapped<ApprovalRules>(`${ENDPOINT}/rules`),
  saveRules: (body: ApprovalRules) => httpClient.putUnwrapped<ApprovalRules>(`${ENDPOINT}/rules`, body),
  options: () => httpClient.getUnwrapped<ApprovalOptions>(`${ENDPOINT}/options`),
  workflows: () => httpClient.getUnwrapped<Workflow[]>(`${ENDPOINT}/workflows`),
  createWorkflow: (body: WorkflowRequest) => httpClient.postUnwrapped<Workflow>(`${ENDPOINT}/workflows`, body),
  updateWorkflow: (id: string, body: WorkflowRequest) => httpClient.putUnwrapped<Workflow>(`${ENDPOINT}/workflows/${id}`, body),
  setWorkflowActive: (id: string, isActive: boolean) => httpClient.putUnwrapped<Workflow>(`${ENDPOINT}/workflows/${id}/active`, { isActive }),
  deleteWorkflow: (id: string) => httpClient.delete(`${ENDPOINT}/workflows/${id}`),
  delegations: () => httpClient.getUnwrapped<Delegation[]>(`${ENDPOINT}/delegations`),
  delegate: (body: DelegationRequest) => httpClient.postUnwrapped<Delegation>(`${ENDPOINT}/delegations`, body),
  removeDelegation: (id: string) => httpClient.delete(`${ENDPOINT}/delegations/${id}`),
};

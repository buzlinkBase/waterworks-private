import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { ApprovalInbox, ApprovalRules } from "../models/approval.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "approvals");

export const approvalApi = {
  inbox: () => httpClient.getUnwrapped<ApprovalInbox>(`${ENDPOINT}/inbox`),
  rules: () => httpClient.getUnwrapped<ApprovalRules>(`${ENDPOINT}/rules`),
  saveRules: (body: ApprovalRules) => httpClient.putUnwrapped<ApprovalRules>(`${ENDPOINT}/rules`, body),
};

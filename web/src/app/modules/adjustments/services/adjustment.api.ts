import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { Adjustment, AdjustmentPage, AdjustmentQuery, AdjustmentRequest, BillOption } from "../models/adjustment.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "adjustments");

export const adjustmentApi = {
  search: (params: AdjustmentQuery) => httpClient.getUnwrapped<AdjustmentPage>(ENDPOINT, { params }),
  bills: (consumerId: string) => httpClient.getUnwrapped<BillOption[]>(`${ENDPOINT}/bills`, { params: { consumerId } }),
  request: (body: AdjustmentRequest) => httpClient.postUnwrapped<Adjustment>(ENDPOINT, body),
  approve: (id: string, note: string | null) => httpClient.postUnwrapped<Adjustment>(`${ENDPOINT}/${id}/approve`, { note }),
  reject: (id: string, reason: string) => httpClient.postUnwrapped<Adjustment>(`${ENDPOINT}/${id}/reject`, { reason }),
  cancel: (id: string) => httpClient.postUnwrapped<Adjustment>(`${ENDPOINT}/${id}/cancel`),
};

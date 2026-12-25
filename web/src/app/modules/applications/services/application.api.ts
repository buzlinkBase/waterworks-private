import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { Application, ApplicationPage, ApplicationQuery, ApplyRequest, Fee, FeeRequest, FeeWaiverRequest, InspectRequest, InstallRequest } from "../models/application.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "applications");

export const applicationApi = {
  fees: () => httpClient.getUnwrapped<Fee[]>(`${ENDPOINT}/fees`),
  createFee: (body: FeeRequest) => httpClient.postUnwrapped<Fee>(`${ENDPOINT}/fees`, body),
  updateFee: (id: string, body: FeeRequest) => httpClient.putUnwrapped<Fee>(`${ENDPOINT}/fees/${id}`, body),
  search: (params: ApplicationQuery) => httpClient.getUnwrapped<ApplicationPage>(ENDPOINT, { params }),
  apply: (body: ApplyRequest) => httpClient.postUnwrapped<Application>(ENDPOINT, body),
  cancel: (id: string) => httpClient.postUnwrapped<Application>(`${ENDPOINT}/${id}/cancel`),
  inspect: (id: string, body: InspectRequest) => httpClient.postUnwrapped<Application>(`${ENDPOINT}/${id}/inspect`, body),
  approve: (id: string, note: string | null) => httpClient.postUnwrapped<Application>(`${ENDPOINT}/${id}/approve`, { note }),
  reject: (id: string, reason: string) => httpClient.postUnwrapped<Application>(`${ENDPOINT}/${id}/reject`, { reason }),
  requestFeeWaiver: (id: string, body: FeeWaiverRequest) => httpClient.postUnwrapped<Application>(`${ENDPOINT}/${id}/fee-waiver`, body),
  install: (id: string, body: InstallRequest) => httpClient.postUnwrapped<Application>(`${ENDPOINT}/${id}/install`, body),
  activate: (id: string) => httpClient.postUnwrapped<Application>(`${ENDPOINT}/${id}/activate`),
};

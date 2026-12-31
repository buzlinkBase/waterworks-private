import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { MovePreview, MoveRequest, Transfer, TransferCheck, TransferInspectRequest, TransferPage, TransferQuery, TransferRequest, TransferRules } from "../models/transfer.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "transfers");

export const transferApi = {
  rules: () => httpClient.getUnwrapped<TransferRules>(`${ENDPOINT}/rules`),
  saveRules: (body: TransferRules) => httpClient.putUnwrapped<TransferRules>(`${ENDPOINT}/rules`, body),
  check: (consumerId: string) => httpClient.getUnwrapped<TransferCheck>(`${ENDPOINT}/check/${consumerId}`),
  search: (params: TransferQuery) => httpClient.getUnwrapped<TransferPage>(ENDPOINT, { params }),
  request: (body: TransferRequest) => httpClient.postUnwrapped<Transfer>(ENDPOINT, body),
  saveDocuments: (id: string, documents: string[]) => httpClient.putUnwrapped<Transfer>(`${ENDPOINT}/${id}/documents`, { documents }),
  inspect: (id: string, body: TransferInspectRequest) => httpClient.postUnwrapped<Transfer>(`${ENDPOINT}/${id}/inspect`, body),
  approve: (id: string, note: string | null) => httpClient.postUnwrapped<Transfer>(`${ENDPOINT}/${id}/approve`, { note }),
  reject: (id: string, reason: string) => httpClient.postUnwrapped<Transfer>(`${ENDPOINT}/${id}/reject`, { reason }),
  cancel: (id: string) => httpClient.postUnwrapped<Transfer>(`${ENDPOINT}/${id}/cancel`),
  movePreview: (id: string, on: string | null, reading: number | null, otherMeter: boolean) =>
    httpClient.getUnwrapped<MovePreview>(`${ENDPOINT}/${id}/move-preview`, { params: { on: on ?? undefined, reading: reading ?? undefined, otherMeter } }),
  move: (id: string, body: MoveRequest) => httpClient.postUnwrapped<Transfer>(`${ENDPOINT}/${id}/move`, body),
};

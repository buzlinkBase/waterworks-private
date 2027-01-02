import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { CorrectInstallationRequest, MeterConditionLog, MeterListItem, MeterPage, MeterQuery, MeterRequest, RemoveMeterPreview, RemoveMeterRequest } from "../models/meter.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "meters");

export const meterApi = {
  search: (params: MeterQuery) => httpClient.getUnwrapped<MeterPage>(ENDPOINT, { params }),
  save: (id: string | null, body: MeterRequest) =>
    id ? httpClient.putUnwrapped<MeterListItem>(`${ENDPOINT}/${id}`, body) : httpClient.postUnwrapped<MeterListItem>(ENDPOINT, body),
  setCondition: (id: string, defective: boolean, reason: string) => httpClient.postUnwrapped<MeterListItem>(`${ENDPOINT}/${id}/condition`, { defective, reason }),
  history: (id: string) => httpClient.getUnwrapped<MeterConditionLog[]>(`${ENDPOINT}/${id}/history`),
  removePreview: (assignmentId: string, on: string | null, reading: number | null) =>
    httpClient.getUnwrapped<RemoveMeterPreview>(`${ENDPOINT}/assignments/${assignmentId}/remove-preview`, { params: { on: on ?? undefined, reading: reading ?? undefined } }),
  correctInstallation: (assignmentId: string, body: CorrectInstallationRequest) => httpClient.put(`${ENDPOINT}/assignments/${assignmentId}/installation`, body),
  remove: (assignmentId: string, body: RemoveMeterRequest) => httpClient.post(`${ENDPOINT}/assignments/${assignmentId}/remove`, body),
};

import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { MeterListItem, MeterPage, MeterQuery, MeterRequest, RemoveMeterRequest } from "../models/meter.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "meters");

export const meterApi = {
  search: (params: MeterQuery) => httpClient.getUnwrapped<MeterPage>(ENDPOINT, { params }),
  save: (id: string | null, body: MeterRequest) =>
    id ? httpClient.putUnwrapped<MeterListItem>(`${ENDPOINT}/${id}`, body) : httpClient.postUnwrapped<MeterListItem>(ENDPOINT, body),
  remove: (assignmentId: string, body: RemoveMeterRequest) => httpClient.post(`${ENDPOINT}/assignments/${assignmentId}/remove`, body),
};

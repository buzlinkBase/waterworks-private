import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { CopyForwardResult, CreatePeriodRequest, LockRequest, PeriodDetail, PeriodListItem, Schedule, ScheduleRequest, UnbilledResult } from "../models/period.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "periods");

export const periodApi = {
  list: () => httpClient.getUnwrapped<PeriodListItem[]>(ENDPOINT),
  get: (id: string) => httpClient.getUnwrapped<PeriodDetail>(`${ENDPOINT}/${id}`),
  create: (body: CreatePeriodRequest) => httpClient.postUnwrapped<PeriodDetail>(ENDPOINT, body),
  remove: (id: string) => httpClient.delete(`${ENDPOINT}/${id}`),
  saveSchedule: (id: string, body: ScheduleRequest) => httpClient.putUnwrapped<Schedule>(`${ENDPOINT}/${id}/schedules`, body),
  copyForward: (id: string) => httpClient.postUnwrapped<CopyForwardResult>(`${ENDPOINT}/${id}/schedules/copy-forward`),
  unbilled: (id: string) => httpClient.getUnwrapped<UnbilledResult>(`${ENDPOINT}/${id}/unbilled`),
  lock: (id: string, body: LockRequest) => httpClient.postUnwrapped<PeriodDetail>(`${ENDPOINT}/${id}/lock`, body),
  unlock: (id: string, reason: string) => httpClient.postUnwrapped<PeriodDetail>(`${ENDPOINT}/${id}/unlock`, { reason }),
};

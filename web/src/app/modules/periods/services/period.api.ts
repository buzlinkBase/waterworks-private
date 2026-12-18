import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { CopyForwardResult, PeriodDetail, PeriodListItem, Schedule, ScheduleRequest } from "../models/period.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "periods");

export const periodApi = {
  list: () => httpClient.getUnwrapped<PeriodListItem[]>(ENDPOINT),
  get: (id: string) => httpClient.getUnwrapped<PeriodDetail>(`${ENDPOINT}/${id}`),
  create: (year: number, month: number) => httpClient.postUnwrapped<PeriodDetail>(ENDPOINT, { year, month }),
  saveSchedule: (id: string, body: ScheduleRequest) => httpClient.putUnwrapped<Schedule>(`${ENDPOINT}/${id}/schedules`, body),
  copyForward: (id: string) => httpClient.postUnwrapped<CopyForwardResult>(`${ENDPOINT}/${id}/schedules/copy-forward`),
  setLocked: (id: string, locked: boolean, reason?: string) =>
    httpClient.postUnwrapped<PeriodDetail>(`${ENDPOINT}/${id}/${locked ? "lock" : "unlock"}`, locked ? undefined : { reason }),
};

import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { RouteDto } from "@/app/modules/structure/models/structure.model";
import type { PeriodListItem } from "@/app/modules/periods/models/period.model";
import type { CaptureEntry, CaptureOutcome, ReadingFind, ReadingPage, ReadingQuery, ReadingSheet, ReviewOutcome } from "../models/reading.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "readings");

export const readingApi = {
  periods: () => httpClient.getUnwrapped<PeriodListItem[]>(`${ENDPOINT}/periods`),
  routes: () => httpClient.getUnwrapped<RouteDto[]>(`${ENDPOINT}/routes`),
  sheet: (periodId: string, routeId: string) => httpClient.getUnwrapped<ReadingSheet>(`${ENDPOINT}/sheet`, { params: { periodId, routeId } }),
  find: (periodId: string, search: string) => httpClient.getUnwrapped<ReadingFind>(`${ENDPOINT}/find`, { params: { periodId, search } }),
  capture: (billingPeriodId: string, entries: CaptureEntry[]) => httpClient.postUnwrapped<CaptureOutcome[]>(`${ENDPOINT}/capture`, { billingPeriodId, entries }),
  search: (params: ReadingQuery) => httpClient.getUnwrapped<ReadingPage>(ENDPOINT, { params }),
  approve: (readingIds: string[]) => httpClient.postUnwrapped<ReviewOutcome[]>(`${ENDPOINT}/approve`, { readingIds }),
  reject: (readingIds: string[], reason: string) => httpClient.postUnwrapped<ReviewOutcome[]>(`${ENDPOINT}/reject`, { readingIds, reason }),
};

import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { Analytics, AnalyticsDetails, Dashboard } from "../models/analytics.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "analytics");

export const analyticsApi = {
  dashboard: () => httpClient.getUnwrapped<Dashboard>(`${ENDPOINT}/dashboard`),
  analytics: (from?: string, to?: string) => httpClient.getUnwrapped<Analytics>(ENDPOINT, { params: { from, to } }),
  details: (from?: string, to?: string) => httpClient.getUnwrapped<AnalyticsDetails>(`${ENDPOINT}/details`, { params: { from, to } }),
};

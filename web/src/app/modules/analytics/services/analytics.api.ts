import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { AnalyticsArea, AnalyticsDrill, AnalyticsFilter, AnalyticsRecords, AnalyticsResult, Dashboard } from "../models/analytics.model";

const url = (path: string) => buildApiUrl(API_PREFIX.waterworks ?? "", `analytics/${path}`);

export const analyticsApi = {
  dashboard: () => httpClient.getUnwrapped<Dashboard>(url("dashboard")),
  get: (area: AnalyticsArea, filter: AnalyticsFilter) => httpClient.getUnwrapped<AnalyticsResult>(url(area), { params: filter }),
  records: (area: AnalyticsArea, filter: AnalyticsFilter, drill: AnalyticsDrill) =>
    httpClient.getUnwrapped<AnalyticsRecords>(url(`${area}/records`), { params: { ...filter, ...drill } }),
};

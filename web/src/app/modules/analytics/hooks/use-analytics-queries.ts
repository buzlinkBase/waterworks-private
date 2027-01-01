import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { MANUAL_REFRESH } from "@onepunch/core/query-client";
import type { AnalyticsArea, AnalyticsDrill, AnalyticsFilter } from "../models/analytics.model";
import { analyticsApi } from "../services/analytics.api";

export const ANALYTICS_QUERY_KEY = ["waterworks", "analytics"] as const;

export const useDashboard = (enabled = true) =>
  useQuery({ queryKey: [...ANALYTICS_QUERY_KEY, "dashboard"], queryFn: analyticsApi.dashboard, enabled, staleTime: 60_000 });

/** One page's figures. The last ones stay on screen while a changed filter loads. */
export const useAnalytics = (area: AnalyticsArea, filter: AnalyticsFilter) =>
  useQuery({
    queryKey: [...ANALYTICS_QUERY_KEY, area, filter], queryFn: () => analyticsApi.get(area, filter), ...MANUAL_REFRESH,
    placeholderData: (previous, query) => (query?.queryKey[2] === area ? keepPreviousData(previous) : undefined),
  });

/** What a figure is made of, once one is opened. */
export const useAnalyticsRecords = (area: AnalyticsArea, filter: AnalyticsFilter, drill: AnalyticsDrill | null) =>
  useQuery({ queryKey: [...ANALYTICS_QUERY_KEY, area, "records", filter, drill], queryFn: () => analyticsApi.records(area, filter, drill!), enabled: !!drill });

import { useQuery } from "@tanstack/react-query";
import { analyticsApi } from "../services/analytics.api";

export const ANALYTICS_QUERY_KEY = ["waterworks", "analytics"] as const;

export const useDashboard = (enabled = true) =>
  useQuery({ queryKey: [...ANALYTICS_QUERY_KEY, "dashboard"], queryFn: analyticsApi.dashboard, enabled, staleTime: 60_000 });

export const useAnalytics = (from?: string, to?: string) =>
  useQuery({ queryKey: [...ANALYTICS_QUERY_KEY, "range", from, to], queryFn: () => analyticsApi.analytics(from, to), staleTime: 60_000 });

export const useAnalyticsDetails = (from: string | undefined, to: string | undefined, enabled: boolean) =>
  useQuery({ queryKey: [...ANALYTICS_QUERY_KEY, "details", from, to], queryFn: () => analyticsApi.details(from, to), enabled, staleTime: 60_000 });

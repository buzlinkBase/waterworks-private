import { useQuery } from "@tanstack/react-query";
import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";

export const REPORTS_ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "reports");

export interface ReportInfo { key: string; title: string; description: string; needsPeriod: boolean; needsDates: boolean; needsConsumer: boolean }

/** What each report is about and asks for. */
export const useReportCatalog = () => useQuery({ queryKey: ["waterworks", "reports"], queryFn: () => httpClient.getUnwrapped<ReportInfo[]>(REPORTS_ENDPOINT) });

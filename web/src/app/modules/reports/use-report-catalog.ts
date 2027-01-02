import { useQuery } from "@tanstack/react-query";
import httpClient from "@onepunch/core/http/http-client";
import type { RouteDto } from "@/app/modules/structure/models/structure.model";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";

export const REPORTS_ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "reports");

export interface ReportInfo { key: string; title: string; description: string; needsPeriod: boolean; needsDates: boolean; needsConsumer: boolean; hasPlaces: boolean }

/** What each report is about and asks for. */
export const useReportCatalog = () => useQuery({ queryKey: ["waterworks", "reports"], queryFn: () => httpClient.getUnwrapped<ReportInfo[]>(REPORTS_ENDPOINT) });

/** The routes, with their zones, for everyone who may see reports: the setup pages ask for more. */
export const useReportRoutes = () => useQuery({ queryKey: ["waterworks", "structure", "report-routes"], queryFn: () => httpClient.getUnwrapped<RouteDto[]>(`${REPORTS_ENDPOINT}/routes`) });

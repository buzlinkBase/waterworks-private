import { useQuery } from "@tanstack/react-query";
import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";

export interface ChecklistItem { key: string; title: string; done: boolean; count: number; required: boolean }

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "location");

export const useSetupChecklist = () =>
  useQuery({ queryKey: ["waterworks", "location", "checklist"], queryFn: () => httpClient.getUnwrapped<ChecklistItem[]>(`${ENDPOINT}/checklist`) });

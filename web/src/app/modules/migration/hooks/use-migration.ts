import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";

export interface MigrationStep { key: string; done: boolean; required: boolean; count: number; missing: number }
export interface MigrationStatus { completedAt: string | null; completedBy: string | null; steps: MigrationStep[] }

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "location/migration");
const KEY = ["waterworks", "location", "migration"] as const;

/** Asked again on each visit: the steps are done on other pages. */
export const useMigration = () =>
  useQuery({ queryKey: KEY, queryFn: () => httpClient.getUnwrapped<MigrationStatus>(ENDPOINT), refetchOnMount: "always" });

/** Declare the migration complete, or reopen it. */
export function useSetMigration() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (action: "complete" | "reopen") => httpClient.postUnwrapped<MigrationStatus>(`${ENDPOINT}/${action}`),
    onSuccess: (status) => queryClient.setQueryData(KEY, status),
  });
}

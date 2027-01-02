import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { locationApi } from "../services/location.api";

export const LOCATION_STATUS_QUERY_KEY = ["waterworks", "location", "status"] as const;

export const DEVELOPMENT_TOOLS_QUERY_KEY = ["waterworks", "development"] as const;

/** How often to ask again while the setup runs, so the steps tick over. */
const RUNNING_POLL_MS = 1500;

export function useLocationStatus() {
  return useQuery({
    queryKey: LOCATION_STATUS_QUERY_KEY,
    queryFn: locationApi.getStatus,
    refetchInterval: (query) =>
      query.state.data?.state === "Running" ? RUNNING_POLL_MS : false,
  });
}

/** Whether the server lets this person purge the location. False until it says so. */
export function usePurgeEnabled(canEdit: boolean) {
  const { data } = useQuery({ queryKey: DEVELOPMENT_TOOLS_QUERY_KEY, queryFn: locationApi.getTools, enabled: canEdit });
  return canEdit && data?.purgeEnabled === true;
}

export function useSetupLocation() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: locationApi.setup,
    onSuccess: (status) => {
      queryClient.setQueryData(LOCATION_STATUS_QUERY_KEY, status);
    },
  });
}

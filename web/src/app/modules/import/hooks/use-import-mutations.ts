import { useMutation, useQueryClient } from "@tanstack/react-query";
import { importApi } from "../services/import.api";

export const usePreviewImport = () => useMutation({ mutationFn: importApi.preview });

export function useCommitImport() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: importApi.commit,
    // A load adds consumers, meters, structure and ledger lines: every list is stale.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["waterworks"] }),
  });
}

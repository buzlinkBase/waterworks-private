import { useMutation, useQueryClient } from "@tanstack/react-query";
import type { ImportKind } from "../constants/import-kinds";
import type { ImportRequest } from "../models/import.model";
import { importApi } from "../services/import.api";

export const usePreviewImport = (kind: ImportKind) => useMutation({ mutationFn: (request: ImportRequest) => importApi.preview(kind, request) });

export function useCommitImport(kind: ImportKind) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (request: ImportRequest) => importApi.commit(kind, request),
    // A load can add consumers, meters, structure and ledger lines: every list is stale.
    onSuccess: () => queryClient.invalidateQueries({ queryKey: ["waterworks"] }),
  });
}

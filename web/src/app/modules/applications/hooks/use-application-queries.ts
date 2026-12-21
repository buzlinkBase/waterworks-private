import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { applicationApi } from "../services/application.api";
import type { ApplicationQuery, ApplyRequest, FeeRequest, InspectRequest, InstallRequest } from "../models/application.model";

const KEY = ["waterworks", "applications"] as const;

export const useApplications = (query: ApplicationQuery) =>
  useQuery({ queryKey: [...KEY, "list", query], queryFn: () => applicationApi.search(query), placeholderData: keepPreviousData });
export const useFees = () => useQuery({ queryKey: [...KEY, "fees"], queryFn: applicationApi.fees });

function useApplicationMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: KEY });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "consumers"] });
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "meters"] });
    },
  });
}

export const useSaveFee = () => useApplicationMutation((v: { id?: string; body: FeeRequest }) => (v.id ? applicationApi.updateFee(v.id, v.body) : applicationApi.createFee(v.body)));
export const useApply = () => useApplicationMutation((body: ApplyRequest) => applicationApi.apply(body));
export const useCancelApplication = () => useApplicationMutation((id: string) => applicationApi.cancel(id));
export const useInspect = () => useApplicationMutation((v: { id: string; body: InspectRequest }) => applicationApi.inspect(v.id, v.body));
export const useApproveApplication = () => useApplicationMutation((v: { id: string; note: string | null }) => applicationApi.approve(v.id, v.note));
export const useRejectApplication = () => useApplicationMutation((v: { id: string; reason: string }) => applicationApi.reject(v.id, v.reason));
export const useInstall = () => useApplicationMutation((v: { id: string; body: InstallRequest }) => applicationApi.install(v.id, v.body));
export const useActivate = () => useApplicationMutation((id: string) => applicationApi.activate(id));

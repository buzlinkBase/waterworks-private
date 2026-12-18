import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { masterDataApi } from "../services/master-data.api";
import type { ClassificationRequest, MeterBrandRequest } from "../models/master-data.model";

export const MASTER_DATA_QUERY_KEY = ["waterworks", "master-data"] as const;

export const useClassifications = () => useQuery({ queryKey: [...MASTER_DATA_QUERY_KEY, "classifications"], queryFn: masterDataApi.classifications });
export const useMeterBrands = () => useQuery({ queryKey: [...MASTER_DATA_QUERY_KEY, "meter-brands"], queryFn: masterDataApi.meterBrands });

function useSave<TBody>(save: (id: string | null, body: TBody) => Promise<unknown>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string | null; body: TBody }) => save(id, body),
    onSuccess: () => queryClient.invalidateQueries({ queryKey: MASTER_DATA_QUERY_KEY }),
  });
}

export const useSaveClassification = () => useSave<ClassificationRequest>(masterDataApi.saveClassification);
export const useSaveMeterBrand = () => useSave<MeterBrandRequest>(masterDataApi.saveMeterBrand);

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { masterDataApi } from "../services/master-data.api";
import type { ClassificationRequest, FeeTypeRequest, MeterBrandRequest, PaymentAppRequest } from "../models/master-data.model";

export const MASTER_DATA_QUERY_KEY = ["waterworks", "master-data"] as const;

export const useClassifications = () => useQuery({ queryKey: [...MASTER_DATA_QUERY_KEY, "classifications"], queryFn: masterDataApi.classifications });
export const useMeterBrands = () => useQuery({ queryKey: [...MASTER_DATA_QUERY_KEY, "meter-brands"], queryFn: masterDataApi.meterBrands });
export const usePaymentApps = () => useQuery({ queryKey: [...MASTER_DATA_QUERY_KEY, "payment-apps"], queryFn: masterDataApi.paymentApps });
export const useFeeTypes = () => useQuery({ queryKey: [...MASTER_DATA_QUERY_KEY, "fee-types"], queryFn: masterDataApi.feeTypes });

function useSave<TBody>(save: (id: string | null, body: TBody) => Promise<unknown>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, body }: { id: string | null; body: TBody }) => save(id, body),
    onSuccess: () => {
      // The payment filters list the payment apps too.
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "cashiering", "channels"] });
      // The fee schedule shows the names of the fee types.
      void queryClient.invalidateQueries({ queryKey: ["waterworks", "applications"] });
      return queryClient.invalidateQueries({ queryKey: MASTER_DATA_QUERY_KEY });
    },
  });
}

export const useSaveClassification = () => useSave<ClassificationRequest>(masterDataApi.saveClassification);
export const useSaveMeterBrand = () => useSave<MeterBrandRequest>(masterDataApi.saveMeterBrand);
export const useSaveFeeType = () => useSave<FeeTypeRequest>(masterDataApi.saveFeeType);
export const useSavePaymentApp = () => useSave<PaymentAppRequest>(masterDataApi.savePaymentApp);

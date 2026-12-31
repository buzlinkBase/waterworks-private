import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { chargeApi } from "../services/charge.api";
import type { DiscountTypeRequest, EarlyPaymentRequest, PenaltyRequest, PresetRequest, SurchargeRequest, Terminology } from "../models/charge.model";
import { DEFAULT_TERMS } from "../utils/charge-summary";

const KEY = ["waterworks", "charges"] as const;
// The discount types list is also read by the enrollment pages, so a change must refresh both.
const DISCOUNTS_KEY = ["waterworks", "discounts"] as const;

export const usePenalties = () => useQuery({ queryKey: [...KEY, "penalties"], queryFn: chargeApi.penalties });
export const useEarlyPayments = () => useQuery({ queryKey: [...KEY, "early-payments"], queryFn: chargeApi.earlyPayments });
export const useSurcharges = () => useQuery({ queryKey: [...KEY, "surcharges"], queryFn: chargeApi.surcharges });
export const useDiscountTypeList = () => useQuery({ queryKey: [...DISCOUNTS_KEY, "types"], queryFn: chargeApi.discountTypes });
export const usePresets = () => useQuery({ queryKey: [...KEY, "presets"], queryFn: chargeApi.presets });
export const useTerminologyQuery = () => useQuery({ queryKey: [...KEY, "terminology"], queryFn: chargeApi.terminology });

/** The words this location uses for its three kinds of charge; the defaults while they load. */
export function useTerminology(): Terminology {
  return useTerminologyQuery().data ?? DEFAULT_TERMS;
}

function useChargeMutation<TVars, TResult>(run: (vars: TVars) => Promise<TResult>) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      void queryClient.invalidateQueries({ queryKey: KEY });
      void queryClient.invalidateQueries({ queryKey: DISCOUNTS_KEY });
    },
  });
}

export const useSavePenalty = () => useChargeMutation((v: { id?: string; body: PenaltyRequest }) => chargeApi.savePenalty(v.id, v.body));
export const useClonePenalty = () => useChargeMutation(chargeApi.clonePenalty);
export const useSaveEarlyPayment = () => useChargeMutation((v: { id?: string; body: EarlyPaymentRequest }) => chargeApi.saveEarlyPayment(v.id, v.body));
export const useSaveSurcharge = () => useChargeMutation((v: { id?: string; body: SurchargeRequest }) => chargeApi.saveSurcharge(v.id, v.body));
export const useCloneSurcharge = () => useChargeMutation(chargeApi.cloneSurcharge);
export const useSaveDiscountType = () => useChargeMutation((v: { id?: string; body: DiscountTypeRequest }) => chargeApi.saveDiscountType(v.id, v.body));
export const useCloneDiscountType = () => useChargeMutation(chargeApi.cloneDiscountType);
export const useSaveTerminology = () => useChargeMutation(chargeApi.saveTerminology);
export const useSavePreset = () => useChargeMutation((v: { id?: string; body: PresetRequest }) => chargeApi.savePreset(v.id, v.body));
export const useDeletePreset = () => useChargeMutation(chargeApi.deletePreset);

import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { ChargePresets, PresetRequest, DiscountType, DiscountTypeRequest, EarlyPayment, EarlyPaymentRequest, Penalty, PenaltyRequest, Preview, PreviewRequest, Surcharge, SurchargeRequest, Terminology } from "../models/charge.model";

const url = (path: string) => buildApiUrl(API_PREFIX.waterworks ?? "", path);

export const chargeApi = {
  penalties: () => httpClient.getUnwrapped<Penalty[]>(url("penalties")),
  savePenalty: (id: string | undefined, body: PenaltyRequest) => id ? httpClient.putUnwrapped<Penalty>(url(`penalties/${id}`), body) : httpClient.postUnwrapped<Penalty>(url("penalties"), body),
  clonePenalty: (id: string) => httpClient.postUnwrapped<Penalty>(url(`penalties/${id}/clone`), {}),

  earlyPayments: () => httpClient.getUnwrapped<EarlyPayment[]>(url("early-payments")),
  saveEarlyPayment: (id: string | undefined, body: EarlyPaymentRequest) => id ? httpClient.putUnwrapped<EarlyPayment>(url(`early-payments/${id}`), body) : httpClient.postUnwrapped<EarlyPayment>(url("early-payments"), body),

  surcharges: () => httpClient.getUnwrapped<Surcharge[]>(url("surcharges")),
  saveSurcharge: (id: string | undefined, body: SurchargeRequest) => id ? httpClient.putUnwrapped<Surcharge>(url(`surcharges/${id}`), body) : httpClient.postUnwrapped<Surcharge>(url("surcharges"), body),
  cloneSurcharge: (id: string) => httpClient.postUnwrapped<Surcharge>(url(`surcharges/${id}/clone`), {}),

  discountTypes: () => httpClient.getUnwrapped<DiscountType[]>(url("discounts/types")),
  saveDiscountType: (id: string | undefined, body: DiscountTypeRequest) => id ? httpClient.putUnwrapped<DiscountType>(url(`discounts/types/${id}`), body) : httpClient.postUnwrapped<DiscountType>(url("discounts/types"), body),
  cloneDiscountType: (id: string) => httpClient.postUnwrapped<DiscountType>(url(`discounts/types/${id}/clone`), {}),

  terminology: () => httpClient.getUnwrapped<Terminology>(url("charges/terminology")),
  saveTerminology: (body: Terminology) => httpClient.putUnwrapped<Terminology>(url("charges/terminology"), body),
  presets: () => httpClient.getUnwrapped<ChargePresets>(url("charges/presets")),
  savePreset: (id: string | undefined, body: PresetRequest) => id ? httpClient.putUnwrapped<ChargePresets>(url(`charges/presets/${id}`), body) : httpClient.postUnwrapped<ChargePresets>(url("charges/presets"), body),
  deletePreset: (id: string) => httpClient.delete(url(`charges/presets/${id}`)),
  // The try-out panel shows its own message, so the global error toast would only say it twice.
  preview: (body: PreviewRequest) => httpClient.postUnwrapped<Preview>(url("charges/preview"), body, { _skipErrorNotification: true }),
};

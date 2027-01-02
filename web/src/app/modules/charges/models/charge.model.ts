export type PenaltyMethod = "Percent" | "Flat";
export type PenaltyRecurrence = "Once" | "EveryBill";
export type SurchargeMethod = "Fixed" | "Percent" | "PerCubicMeter";
/** What a percentage surcharge is taken from: the water charge before discounts, or after the ones that come off the water charge. */
export type ChargeBase = "Water" | "NetWater";
/** How a discount's cubic-metre limit works: no discount on a bigger bill, or the discount only on the first cubic metres. */
export type DiscountConsumptionRule = "OnlyIfBillAtMost" | "FirstCubicMetersOnly";
export type DiscountMethod = "Percent" | "Fixed";
export type DiscountBase = "WaterCharge" | "WaterAndSurcharges";

export interface PenaltyRequest {
  name: string; isEnabled: boolean; method: PenaltyMethod; value: number; graceDays: number; recurrence: PenaltyRecurrence; capPercent: number | null;
  minAmount: number | null; maxAmount: number | null; classificationId: string | null; effectiveFrom: string | null; effectiveTo: string | null;
  labelTemplate: string | null; sortOrder: number;
}
export interface Penalty extends PenaltyRequest { id: string; classificationName: string | null }

/** What an incentive rewards: paid some days before the due date, or some months before it. */
export type EarlyPaymentTiming = "BeforeDueDate" | "MonthsAhead";
export interface EarlyPaymentRequest {
  name: string; isEnabled: boolean; timing: EarlyPaymentTiming; /** Days or months before the due date, by timing. */ lead: number;
  method: PenaltyMethod; value: number; maxAmount: number | null; classificationId: string | null;
  /** The first bill date that can earn it; needed to save. */
  effectiveFrom: string | null; effectiveTo: string | null;
}
export interface EarlyPayment extends EarlyPaymentRequest { id: string; classificationName: string | null }

export interface SurchargeRequest {
  name: string; method: SurchargeMethod; amount: number; minAmount: number | null; maxAmount: number | null; classificationId: string | null;
  effectiveFrom: string | null; effectiveTo: string | null; sortOrder: number; isActive: boolean; base: ChargeBase;
}
/** `isVat`: the location's VAT, charged to every consumer who isn't VAT exempt. */
export interface Surcharge extends SurchargeRequest { id: string; classificationName: string | null; isVat: boolean }

export interface DiscountTypeRequest {
  code: string; name: string; method: DiscountMethod; value: number; maxConsumption: number | null; requiredDocuments: string[]; validityMonths: number; isActive: boolean;
  appliesTo: DiscountBase; sortOrder: number; canStack: boolean; maxAmountPerBill: number | null; labelTemplate: string | null; effectiveFrom: string | null; effectiveTo: string | null;
  legalBasis: string | null; requiresIdNumber: boolean; consumptionRule: DiscountConsumptionRule; waivedSurchargeIds: string[];
  /** A bill given this discount is not charged E-VAT. */
  exemptsVat: boolean;
}
export interface DiscountType extends DiscountTypeRequest { id: string }

export interface Terminology { penalty: string; discount: string; surcharge: string }

export type ChargeKind = "Penalty" | "Discount" | "Surcharge";

/** A starting point the location keeps: using one only fills the form. */
export interface Preset<T> { id: string; title: string; description: string; values: T; sortOrder: number }

export interface PresetRequest { kind: ChargeKind; title: string; description: string; values: PenaltyRequest | DiscountTypeRequest | SurchargeRequest; sortOrder: number }
export interface ChargePresets { penalties: Preset<PenaltyRequest>[]; discounts: Preset<DiscountTypeRequest>[]; surcharges: Preset<SurchargeRequest>[] }

export interface PreviewRequest {
  meterSize?: string | null;
  classificationId: string; consumption: number; date: string | null; overdueAmount: number; editingId: string | null;
  draftPenalty: PenaltyRequest | null; draftDiscount: DiscountTypeRequest | null; draftSurcharge: SurchargeRequest | null;
  /** Try the bill of a consumer without any discount, instead of one holding them all. */
  withoutDiscounts?: boolean;
}
export interface PreviewLine { kind: string; description: string; amount: number }
export interface Preview { lines: PreviewLine[]; currentCharges: number; rateName: string; meterSize: string | null; sizes: string[] }

export const BLANK_PENALTY: PenaltyRequest = {
  name: "", isEnabled: true, method: "Percent", value: 2, graceDays: 0, recurrence: "Once", capPercent: null, minAmount: null, maxAmount: null,
  classificationId: null, effectiveFrom: null, effectiveTo: null, labelTemplate: null, sortOrder: 0,
};
export const BLANK_SURCHARGE: SurchargeRequest = {
  name: "", method: "Fixed", amount: 0, minAmount: null, maxAmount: null, classificationId: null, effectiveFrom: null, effectiveTo: null, sortOrder: 0, isActive: true, base: "Water",
};
export const BLANK_DISCOUNT: DiscountTypeRequest = {
  code: "", name: "", method: "Percent", value: 5, maxConsumption: null, requiredDocuments: [], validityMonths: 12, isActive: true,
  appliesTo: "WaterCharge", sortOrder: 0, canStack: true, maxAmountPerBill: null, labelTemplate: null, effectiveFrom: null, effectiveTo: null,
  legalBasis: null, requiresIdNumber: false, consumptionRule: "OnlyIfBillAtMost", waivedSurchargeIds: [], exemptsVat: false,
};

/** A discount from the server or a saved preset, with the fields newer than it filled in (a preset saved before they existed has none, or null). */
export const normalizeDiscount = (d: DiscountTypeRequest): DiscountTypeRequest => ({
  ...BLANK_DISCOUNT, ...d, consumptionRule: d.consumptionRule ?? "OnlyIfBillAtMost", waivedSurchargeIds: d.waivedSurchargeIds ?? [], exemptsVat: d.exemptsVat ?? false,
});

/** A surcharge from the server or a saved preset, with the fields newer than it filled in. */
export const normalizeSurcharge = (s: SurchargeRequest): SurchargeRequest => ({ ...BLANK_SURCHARGE, ...s, base: s.base ?? "Water" });

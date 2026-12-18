import { z } from "zod";
import type { RateSetDetail, RateSetRequest, RateTier } from "../models/rate.model";

const money = (label: string) =>
  z.number({ error: `${label} is required` }).min(0, "Can't be negative");

const tier = z.object({
  /** Null on the last row of a list: "no limit". */
  upTo: z.number().positive("Must be above 0").nullable(),
  rate: money("The rate").refine((v) => Math.round(v * 10000) / 10000 === v, "At most 4 decimals"),
  fixedAmount: money("The fixed charge").refine((v) => Math.round(v * 100) / 100 === v, "At most 2 decimals"),
});

const priceList = z.object({
  classificationId: z.string({ error: "Choose the classification" }).min(1, "Choose the classification"),
  meterSize: z.string().trim().max(16, "At most 16 characters").nullable(),
  tiers: z.array(tier).min(1, "Add at least one tier"),
}).superRefine((list, ctx) => {
  list.tiers.forEach((t, i) => {
    const last = i === list.tiers.length - 1;
    if (!last && t.upTo === null) ctx.addIssue({ code: "custom", path: ["tiers", i, "upTo"], message: "Enter where this tier ends" });
    if (i > 0 && t.upTo !== null && list.tiers[i - 1].upTo !== null && t.upTo <= list.tiers[i - 1].upTo!)
      ctx.addIssue({ code: "custom", path: ["tiers", i, "upTo"], message: "Must be above the tier before" });
  });
});

export const rateSetSchema = z.object({
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
  method: z.enum(["Progressive", "WholeUsageBracket"]),
  scope: z.enum(["Location", "Barangay", "Zone", "Route", "Consumer"]),
  scopeId: z.string().nullable(),
  effectiveFrom: z.string({ error: "Choose the first day" }).min(1, "Choose the first day"),
  effectiveTo: z.string().nullable(),
  isActive: z.boolean(),
  lists: z.array(priceList).min(1, "Add at least one price list"),
}).superRefine((v, ctx) => {
  if (v.scope !== "Location" && !v.scopeId) ctx.addIssue({ code: "custom", path: ["scopeId"], message: "Choose which one" });
  if (v.effectiveTo && v.effectiveTo < v.effectiveFrom) ctx.addIssue({ code: "custom", path: ["effectiveTo"], message: "Can't be before the first day" });
});

export type RateFormValues = z.infer<typeof rateSetSchema>;

/** Tiers of the same classification and meter size make one price list. */
export function toFormValues(detail: RateSetDetail): RateFormValues {
  const groups = new Map<string, RateTier[]>();
  for (const t of detail.tiers) {
    const key = `${t.classificationId}|${t.meterSize ?? ""}`;
    groups.set(key, [...(groups.get(key) ?? []), t]);
  }
  return {
    name: detail.name, method: detail.method, scope: detail.scope, scopeId: detail.scopeId,
    effectiveFrom: detail.effectiveFrom, effectiveTo: detail.effectiveTo, isActive: detail.isActive,
    lists: [...groups.values()].map((tiers) => ({
      classificationId: tiers[0].classificationId, meterSize: tiers[0].meterSize,
      tiers: tiers.map((t) => ({ upTo: t.upTo, rate: t.rate, fixedAmount: t.fixedAmount })),
    })),
  };
}

/** The last tier of every list has no limit, whatever the row held. */
export function toRequest(values: RateFormValues): RateSetRequest {
  return {
    name: values.name, method: values.method, scope: values.scope,
    scopeId: values.scope === "Location" ? null : values.scopeId,
    effectiveFrom: values.effectiveFrom, effectiveTo: values.effectiveTo || null, isActive: values.isActive,
    tiers: values.lists.flatMap((list) =>
      list.tiers.map((t, i) => ({
        classificationId: list.classificationId, meterSize: list.meterSize?.trim() || null,
        upTo: i === list.tiers.length - 1 ? null : t.upTo, rate: t.rate, fixedAmount: t.fixedAmount,
      }))),
  };
}

export const BLANK_LIST = (classificationId = ""): RateFormValues["lists"][number] => ({
  classificationId, meterSize: null,
  tiers: [{ upTo: 10, rate: 0, fixedAmount: 0 }, { upTo: null, rate: 0, fixedAmount: 0 }],
});

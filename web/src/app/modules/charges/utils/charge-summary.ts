import { formatDate, formatMoney } from "@/shared/utils/format";
import type { DiscountTypeRequest, EarlyPaymentRequest, PenaltyRequest, SurchargeRequest, Terminology } from "../models/charge.model";

export const DEFAULT_TERMS: Terminology = { penalty: "Penalty", discount: "Discount", surcharge: "Surcharge" };

/** The tokens a bill text may use, by kind of charge. Mirrors LabelTemplate on the server. */
export const PENALTY_TOKENS = ["name", "bill", "basis"] as const;
export const DISCOUNT_TOKENS = ["name", "code", "value"] as const;

/** The first token in a bill text that its kind of charge doesn't offer, or null when the text is fine. */
export function unknownToken(template: string | null | undefined, allowed: readonly string[]): string | null {
  for (const match of (template ?? "").matchAll(/\{([^{}]*)\}/g)) if (!allowed.includes(match[1])) return match[1];
  return null;
}

/** A bill text filled with example values, so the manager sees the line as the consumer will. */
export function fillTemplate(template: string, values: Record<string, string>): string {
  return template.replace(/\{([^{}]*)\}/g, (_, token: string) => values[token] ?? "").trim();
}

export function windowText(from: string | null, to: string | null): string {
  if (!from && !to) return "Always";
  if (from && to) return `${formatDate(from)} – ${formatDate(to)}`;
  return from ? `From ${formatDate(from)}` : `Until ${formatDate(to)}`;
}

const days = (n: number) => `${n} day${n === 1 ? "" : "s"}`;
const num = (n: number) => String(Number(n.toFixed(4)));

/** What a penalty means, in words, so the manager can check it says what they intend. */
export function describePenalty(p: PenaltyRequest, currency: string, who?: string | null): string {
  const amount = p.method === "Percent" ? `${num(p.value)}% of what is unpaid` : formatMoney(p.value, currency);
  const when = p.graceDays === 0 ? "after its penalty date" : `${days(p.graceDays)} after its penalty date`;
  const often = p.recurrence === "Once" ? "once" : "again with every bill run";
  const limits = [
    p.minAmount ? `at least ${formatMoney(p.minAmount, currency)}` : null,
    p.maxAmount ? `at most ${formatMoney(p.maxAmount, currency)} a line` : null,
    p.capPercent ? `at most ${num(p.capPercent)}% of the bill in all` : null,
  ].filter(Boolean);
  return `A bill still unpaid ${when} is charged ${amount}, ${often}${limits.length ? `, ${limits.join(", ")}` : ""}. It is added to the consumer's next bill${who ? `, for ${who} consumers` : ""}.`;
}

/** How early a bill has to be paid. */
export function leadText({ timing, lead }: Pick<EarlyPaymentRequest, "timing" | "lead">): string {
  if (timing === "MonthsAhead") return `${lead} month${lead === 1 ? "" : "s"} or more ahead`;
  return lead === 0 ? "By the due date" : `${days(lead)} or more before due`;
}

export function describeEarlyPayment(r: EarlyPaymentRequest, currency: string): string {
  const amount = r.method === "Percent" ? `${num(r.value)}% of its water charge after discounts` : formatMoney(r.value, currency);
  const when = r.timing === "MonthsAhead" ? `at least ${r.lead} month${r.lead === 1 ? "" : "s"} before its due date, from money paid in advance,`
    : r.lead === 0 ? "by its due date" : `at least ${days(r.lead)} before its due date`;
  return `A bill paid in full ${when} takes ${amount}${r.maxAmount ? `, at most ${formatMoney(r.maxAmount, currency)},` : ""} off the consumer's next bill. Older unpaid bills have to be paid too.`;
}

export function describeSurcharge(s: SurchargeRequest, currency: string, who?: string | null): string {
  const of = s.base === "NetWater" ? "the water charge after discounts" : "the water charge";
  const base = s.method === "Percent" ? `${num(s.amount)}% of ${of}` : s.method === "PerCubicMeter" ? `${formatMoney(s.amount, currency)} for each m³ used` : `${formatMoney(s.amount, currency)} on every bill`;
  const limits = s.method === "Percent" ? [s.minAmount ? `at least ${formatMoney(s.minAmount, currency)}` : null, s.maxAmount ? `at most ${formatMoney(s.maxAmount, currency)}` : null].filter(Boolean) : [];
  return `${s.name || "This charge"} adds ${base}${limits.length ? ` (${limits.join(", ")})` : ""}, for ${who ?? "every"} consumer${who ? "s" : ""}.`;
}

/** `waivedNames` are the names of the surcharges the discount waives, when the caller knows them. */
export function describeDiscount(d: DiscountTypeRequest, currency: string, waivedNames?: string[]): string {
  const amount = d.method === "Percent" ? `${num(d.value)}%` : formatMoney(d.value, currency);
  const from = d.appliesTo === "WaterCharge" ? "the water charge" : "the water charge and the surcharges";
  const parts = [`Takes ${amount} off ${from}`];
  if (d.maxConsumption) parts.push(d.consumptionRule === "FirstCubicMetersOnly" ? `only on the first ${d.maxConsumption} m³` : `for bills up to ${d.maxConsumption} m³`);
  if (d.maxAmountPerBill) parts.push(`never more than ${formatMoney(d.maxAmountPerBill, currency)} a bill`);
  const waives = waivedNames?.length ? ` The consumer is not charged ${waivedNames.join(", ")}.` : d.waivedSurchargeIds?.length ? ` It also waives ${d.waivedSurchargeIds.length} surcharge${d.waivedSurchargeIds.length === 1 ? "" : "s"}.` : "";
  return `${parts.join(", ")}. ${d.canStack ? "Can be combined with other discounts." : "Given alone: a consumer with other discounts gets whichever saves more."}${d.exemptsVat ? " E-VAT is not charged on a bill given this discount." : ""}${waives}${d.requiresIdNumber ? " The ID number must be recorded." : ""}`;
}

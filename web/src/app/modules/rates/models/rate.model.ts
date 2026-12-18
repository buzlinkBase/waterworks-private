export type RateMethod = "Progressive" | "WholeUsageBracket";
export type RateScope = "Location" | "Barangay" | "Zone" | "Route" | "Consumer";
export type RateStatus = "Current" | "Upcoming" | "Expired" | "Inactive";

export interface RateTier { classificationId: string; classificationName: string; meterSize: string | null; upTo: number | null; rate: number; fixedAmount: number }
export interface RateTierRequest { classificationId: string; meterSize: string | null; upTo: number | null; rate: number; fixedAmount: number }

export interface RateSetListItem {
  id: string; name: string; method: RateMethod; scope: RateScope; scopeId: string | null; scopeName: string;
  effectiveFrom: string; effectiveTo: string | null; isActive: boolean; isLocked: boolean; status: RateStatus; tierCount: number;
}

export interface RateSetDetail {
  id: string; name: string; method: RateMethod; scope: RateScope; scopeId: string | null; scopeName: string;
  effectiveFrom: string; effectiveTo: string | null; isActive: boolean; isLocked: boolean; tiers: RateTier[];
}

export interface RateSetRequest {
  name: string; method: RateMethod; scope: RateScope; scopeId: string | null;
  effectiveFrom: string; effectiveTo: string | null; isActive: boolean; tiers: RateTierRequest[];
}

export interface CalculationRequest { classificationId: string; meterSize: string | null; consumption: number }
export interface ChargeLine { description: string; quantity: number; rate: number; amount: number }
export interface TariffResult { total: number; lines: ChargeLine[] }

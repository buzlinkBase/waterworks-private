import type { PagedResult } from "@/shared/models/paged-result.model";

export type MeterState = "InStock" | "Installed" | "Removed" | "Defective";

export interface MeterListItem {
  id: string; meterNo: string; brandId: string | null; brandName: string | null; size: string | null; state: MeterState; remarks: string | null;
  consumerId: string | null; consumerName: string | null; consumerAccountNo: string | null;
}

export interface MeterRequest { meterNo: string; brandId: string | null; size: string | null; remarks: string | null }
export interface CorrectInstallationRequest { fromDate: string; initialReading: number }
export interface RemoveMeterRequest { toDate: string; finalReading: number | null; defective: boolean; unreadableReason: string | null }
/** needsReading is false for a flat rate: nothing is charged by reading. */
export interface RemoveMeterPreview { needsReading: boolean; billedUpTo: number; lastReading: number; usage: number; lines: { description: string; amount: number }[]; amount: number }
export interface MeterConditionLog { id: string; at: string; from: MeterState; to: MeterState; reason: string; by: string }
export interface MeterQuery { search?: string; state?: MeterState; free?: boolean; page: number; pageSize: number }
export type MeterPage = PagedResult<MeterListItem>;

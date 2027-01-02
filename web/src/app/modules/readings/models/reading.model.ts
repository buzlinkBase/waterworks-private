import type { PagedResult } from "@/shared/models/paged-result.model";

export type ReadingState = "None" | "Entered" | "Approved" | "Rejected" | "Unread";
export type ReadingFlag = "BelowPrevious" | "Zero" | "HighConsumption";

export interface SheetRow {
  consumerId: string; accountNo: string; name: string; address: string | null; sequence: number;
  meterNo: string | null; meterSize: string | null; assignmentId: string | null; hasMeter: boolean;
  previousReading: number | null; averageConsumption: number | null;
  readingId: string | null; currentReading: number | null; consumption: number | null; state: ReadingState; flags: ReadingFlag[];
  remarks: string | null; unreadReason: string | null; rejectionReason: string | null;
  /** Barangay, zone and route; only on rows a search found. */
  routeName: string | null;
}

/** What a search found on any route. `more`: others matched too and were left out. */
export interface ReadingFind { period: ReadingSheet["period"]; rows: SheetRow[]; more: boolean }

export interface ReadingSheet { period: { id: string; name: string; isLocked: boolean }; routeId: string; routeName: string; rows: SheetRow[] }

export interface CaptureEntry { consumerId: string; currentReading: number | null; readOn?: string | null; remarks?: string | null; unreadReason?: string | null; clientUuid?: string | null }

export interface CaptureOutcome {
  consumerId: string; accountNo: string; readingId: string | null; state: string; previousReading: number | null; currentReading: number | null;
  consumption: number | null; flags: ReadingFlag[]; error: string | null;
}

export interface ReadingListItem {
  id: string; consumerId: string; accountNo: string; name: string; zoneName: string; routeName: string; periodName: string;
  previousReading: number; currentReading: number | null; consumption: number | null; state: ReadingState; flags: ReadingFlag[];
  readOn: string | null; remarks: string | null; unreadReason: string | null; rejectionReason: string | null;
}

export interface ReadingQuery { periodId?: string; zoneId?: string; routeId?: string; state?: ReadingState; flaggedOnly?: boolean; search?: string; page: number; pageSize: number }
export interface ReviewOutcome { readingId: string; done: boolean; error: string | null }
export type ReadingPage = PagedResult<ReadingListItem>;

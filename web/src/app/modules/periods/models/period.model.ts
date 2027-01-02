/** `canRemove`: open, and nothing was recorded in it yet. */
export interface PeriodListItem { id: string; year: number; month: number; name: string; isLocked: boolean; scheduledZones: number; activeZones: number; canRemove: boolean }

export interface Schedule {
  id: string; zoneId: string; readerName: string | null;
  readingFrom: string; readingTo: string; billDate: string; dueDate: string; penaltyDate: string; disconnectionDate: string;
}

export interface ZoneScheduleRow { zoneId: string; zoneName: string; barangayName: string; schedule: Schedule | null }
export interface PeriodDetail { id: string; year: number; month: number; name: string; isLocked: boolean; zones: ZoneScheduleRow[];
  lockedAt: string | null; lockedBy: string | null; unlockedAt: string | null; unlockedBy: string | null; unlockReason: string | null; draftBills: number;
  unbilledCount: number; unbilledReason: string | null; carryUnbilled: boolean }

/** A consumer with no bill for the month. `kind` is one of the bill run's reasons, or NotMade. `usage` is what this month's reading shows. */
export interface UnbilledConsumer { consumerId: string; accountNo: string; consumerName: string; routeName: string; kind: string; message: string; usage: number | null }
export interface UnbilledResult { consumers: UnbilledConsumer[]; canCarry: boolean }
export interface LockRequest { reason: string | null; carryUnbilled: boolean }

export interface ScheduleRequest {
  zoneId: string; readerName: string | null;
  readingFrom: string; readingTo: string; billDate: string; dueDate: string; penaltyDate: string; disconnectionDate: string;
}

/** `copySchedules` gives every zone its previous schedule, moved to this month. */
export interface CreatePeriodRequest { year: number; month: number; copySchedules: boolean }

export interface CopyForwardResult { created: number; needDates: string[] }

export interface PeriodListItem { id: string; year: number; month: number; name: string; isLocked: boolean; scheduledZones: number; activeZones: number }

export interface Schedule {
  id: string; zoneId: string; readerName: string | null;
  readingFrom: string; readingTo: string; billDate: string; dueDate: string; penaltyDate: string; disconnectionDate: string;
}

export interface ZoneScheduleRow { zoneId: string; zoneName: string; barangayName: string; schedule: Schedule | null }
export interface PeriodDetail { id: string; year: number; month: number; name: string; isLocked: boolean; zones: ZoneScheduleRow[];
  lockedAt: string | null; lockedBy: string | null; unlockedAt: string | null; unlockedBy: string | null; unlockReason: string | null; draftBills: number }

export interface ScheduleRequest {
  zoneId: string; readerName: string | null;
  readingFrom: string; readingTo: string; billDate: string; dueDate: string; penaltyDate: string; disconnectionDate: string;
}

export interface CopyForwardResult { created: number; needDates: string[] }

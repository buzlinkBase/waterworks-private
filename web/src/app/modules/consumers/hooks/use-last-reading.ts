import { useState } from "react";
import type { RemoveMeterPreview } from "@/app/modules/meters/models/meter.model";

/** Where a meter stood when it came off, as typed. */
export interface LastReading { reading: number | null; unreadable: boolean; why: string; defective: boolean }

const BLANK: LastReading = { reading: null, unreadable: false, why: "", defective: false };

/** The fields of a meter that comes off, shared by taking it off and closing the account. */
export function useLastReading() {
  const [value, setValue] = useState<LastReading>(BLANK);
  return {
    value,
    change: (part: Partial<LastReading>) => setValue((now) => ({ ...now, ...part })),
    reset: () => setValue(BLANK),
    /** The reading to price: a meter that can't be read is settled at the last one known. */
    toPrice: (meter: RemoveMeterPreview | null | undefined) => (value.unreadable ? (meter?.lastReading ?? null) : value.reading),
    isComplete: (meter: RemoveMeterPreview) => !meter.needsReading || (value.unreadable ? !!value.why.trim() : value.reading !== null),
    body: (meter: RemoveMeterPreview | null | undefined) => {
      const unreadable = value.unreadable && !!meter?.needsReading;
      return { finalReading: unreadable ? null : value.reading, defective: value.defective, unreadableReason: unreadable ? value.why.trim() : null };
    },
  };
}

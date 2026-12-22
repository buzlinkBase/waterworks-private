import type { ReactNode } from "react";

/** The icons of one table row, kept on a single line so every grid's Actions column looks the same. */
export function RowActions({ children }: { children: ReactNode }) {
  return <span className="inline-flex flex-nowrap items-center gap-1">{children}</span>;
}

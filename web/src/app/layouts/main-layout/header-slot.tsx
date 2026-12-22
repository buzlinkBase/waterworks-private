import { useEffect, useState, type ReactNode } from "react";
import { createPortal } from "react-dom";

/**
 * Puts something right after the page name in the header. The shared app shell draws the header and has no slot
 * there, so this adds the content to the shell's own breadcrumb row. If the row isn't found (the shell changed),
 * nothing is drawn rather than the page breaking.
 */
export function AfterPageName({ children }: { children: ReactNode }) {
  const [row, setRow] = useState<Element | null>(null);
  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- the header is drawn by the shell, so it can only be found after mount
    setRow(document.querySelector(".header-context-top"));
  }, []);
  return row ? createPortal(children, row) : null;
}

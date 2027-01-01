import { useEffect, useState } from "react";

/** The value a moment after it stops changing, so the server is asked once the typing stops. */
export function useSettled<T>(value: T, wait = 350): T {
  const [settled, setSettled] = useState(value);
  useEffect(() => { const t = setTimeout(() => setSettled(value), wait); return () => clearTimeout(t); }, [value, wait]);
  return settled;
}

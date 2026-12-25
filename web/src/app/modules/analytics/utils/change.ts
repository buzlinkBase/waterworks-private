/** "12.5% more than before", or null when there was nothing before to compare with. */
export function change(now: number, before: number): string | null {
  if (before <= 0) return null;
  const percent = Math.round((1000 * (now - before)) / before) / 10;
  return percent === 0 ? "Same as before" : `${Math.abs(percent).toLocaleString()}% ${percent > 0 ? "more" : "less"} than before`;
}

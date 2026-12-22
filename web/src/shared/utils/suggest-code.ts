/**
 * A short code from a name, for the places that keep one beside it: "Meter deposit" becomes "METER-DEPOSIT".
 * Upper case, letters and digits joined by dashes. Whole words are kept while they fit in `max` characters; a
 * first word longer than that is cut.
 */
export function suggestCode(name: string, max = 16): string {
  const words = name.toUpperCase().normalize("NFD").replace(/[\u0300-\u036f]/g, "").split(/[^A-Z0-9]+/).filter(Boolean);
  let code = "";
  for (const word of words) {
    const next = code ? `${code}-${word}` : word;
    if (next.length > max) { if (!code) code = word.slice(0, max); break; }
    code = next;
  }
  return code;
}

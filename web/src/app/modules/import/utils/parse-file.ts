import * as XLSX from "xlsx";
import type { ImportColumn } from "../constants/import-kinds";
import type { ImportRow, ImportRowProblem } from "../models/import.model";

/** The column a downloaded problem file adds; it says what to fix and is not read back. */
export const PROBLEM_HEADER = "Problem";

const normalize = (header: unknown): string => String(header ?? "").toLowerCase().replace(/[^a-z0-9]/g, "");

export interface HeaderMapping {
  /** For each column of the sheet, the field it feeds, or null when it is not one we know. */
  fields: (string | null)[];
  /** Headers in the sheet that were not recognised (their cells are ignored). */
  unknown: string[];
  /** Required columns the sheet does not have. */
  missing: string[];
}

/** Matches headers ignoring case, spaces and punctuation: "Account No." and "account_no" are the same column. */
export function mapHeaders(headers: unknown[], columns: ImportColumn[]): HeaderMapping {
  const used = new Set<string>();
  const unknown: string[] = [];
  const fields = headers.map((header) => {
    const key = normalize(header);
    const column = key ? columns.find((c) => !used.has(c.field) && (normalize(c.label) === key || c.synonyms?.includes(key))) : undefined;
    if (!column) {
      if (key && key !== normalize(PROBLEM_HEADER)) unknown.push(String(header).trim());
      return null;
    }
    used.add(column.field);
    return column.field;
  });
  return { fields, unknown, missing: columns.filter((c) => c.required && !used.has(c.field)).map((c) => c.label) };
}

/** A cell as the text the API reads: dates become yyyy-MM-dd, numbers lose float noise, blanks become null. */
export function cellText(cell: unknown): string | null {
  if (cell === null || cell === undefined) return null;
  if (cell instanceof Date) {
    // Excel dates arrive as local midnight: take the local parts, not the UTC ones.
    const m = String(cell.getMonth() + 1).padStart(2, "0");
    const d = String(cell.getDate()).padStart(2, "0");
    return `${cell.getFullYear()}-${m}-${d}`;
  }
  if (typeof cell === "number") return Number.isFinite(cell) ? String(Number(cell.toPrecision(15))) : null;
  const text = String(cell).trim();
  return text === "" ? null : text;
}

export interface ParsedFile {
  rows: ImportRow[];
  mapping: HeaderMapping;
  /** Lines that were entirely empty, left out. */
  blankLines: number;
}

/** Turns the sheet's cells (first line = headers) into import rows. `row` is the line number in the file. */
export function toImportRows(matrix: unknown[][], columns: ImportColumn[]): ParsedFile {
  const [headers = [], ...lines] = matrix;
  const mapping = mapHeaders(headers, columns);
  const rows: ImportRow[] = [];
  let blankLines = 0;
  lines.forEach((line, index) => {
    const cells: ImportRow["cells"] = {};
    mapping.fields.forEach((field, at) => { if (field) cells[field] = cellText(line[at]); });
    if (Object.values(cells).some((text) => text !== null)) rows.push({ row: index + 2, cells }); else blankLines++;
  });
  return { rows, mapping, blankLines };
}

/** An .xlsx is a zip and an .xls an OLE file; anything else is text. */
const isWorkbook = (bytes: Uint8Array) => (bytes[0] === 0x50 && bytes[1] === 0x4b) || (bytes[0] === 0xd0 && bytes[1] === 0xcf);

/** Excel saves a CSV as UTF-8 or in the Windows alphabet; reading one as the other would spoil the ñ in a name. */
function decodeText(bytes: Uint8Array): string {
  try {
    return new TextDecoder("utf-8", { fatal: true }).decode(bytes);
  } catch {
    return new TextDecoder("windows-1252").decode(bytes);
  }
}

/** Reads the first sheet of an Excel or CSV file in the browser. Nothing is uploaded until the person checks it. */
export async function readSpreadsheet(file: File, columns: ImportColumn[]): Promise<ParsedFile> {
  const bytes = new Uint8Array(await file.arrayBuffer());
  // A CSV's cells stay as typed: read as numbers and dates, account 000123 would become 123 and the size 1/2 a day in January.
  const workbook = isWorkbook(bytes) ? XLSX.read(bytes, { type: "array", cellDates: true }) : XLSX.read(decodeText(bytes), { type: "string", raw: true });
  const sheet = workbook.Sheets[workbook.SheetNames[0]];
  return toImportRows(sheet ? XLSX.utils.sheet_to_json<unknown[]>(sheet, { header: 1, raw: true, defval: null, blankrows: true }) : [], columns);
}

/** The columns worth showing for a file: the template's, and any extra one the file has. */
export const shownColumns = (columns: ImportColumn[], mapping: HeaderMapping): ImportColumn[] =>
  columns.filter((c) => !c.extra || mapping.fields.includes(c.field));

/** One corrected cell. The other rows are untouched. */
export const editCell = (rows: ImportRow[], row: number, field: string, text: string): ImportRow[] =>
  rows.map((r) => (r.row === row ? { ...r, cells: { ...r.cells, [field]: cellText(text) } } : r));

/** The rows that can't load, as they are in the file. */
export function rowsWithErrors(rows: ImportRow[], problems: ImportRowProblem[]): ImportRow[] {
  const bad = new Set(problems.filter((p) => p.errors.length > 0).map((p) => p.row));
  return rows.filter((r) => bad.has(r.row));
}

/** Those rows as a sheet to fix in Excel and choose again, with what is wrong at the end of each. */
export function problemSheet(rows: ImportRow[], problems: ImportRowProblem[], columns: ImportColumn[]): (string | null)[][] {
  const reasons = new Map(problems.map((p) => [p.row, p.errors.join(" ")]));
  return [
    [...columns.map((c) => c.label), PROBLEM_HEADER],
    ...rowsWithErrors(rows, problems).map((r) => [...columns.map((c) => r.cells[c.field] ?? null), reasons.get(r.row) ?? null]),
  ];
}

export function downloadSheet(matrix: (string | null)[][], fileName: string): void {
  const sheet = XLSX.utils.aoa_to_sheet(matrix);
  sheet["!cols"] = matrix[0].map((header) => ({ wch: header === PROBLEM_HEADER ? 60 : 18 }));
  const workbook = XLSX.utils.book_new();
  XLSX.utils.book_append_sheet(workbook, sheet, "Problem rows");
  XLSX.writeFile(workbook, fileName);
}

import * as XLSX from "xlsx";
import type { ConsumerImportRow, ImportField } from "../models/import.model";

/**
 * The columns of the consumers file, with the names people give them. A header matches ignoring case,
 * spaces and punctuation, so "Account No.", "account_no" and "ACCTNO" are the same column.
 */
export const COLUMNS: { field: ImportField; label: string; synonyms: string[]; required?: boolean; example: string }[] = [
  { field: "accountNo", label: "Account no.", example: "000123", synonyms: ["accountno", "accountnumber", "acctno", "acctnumber", "account", "accountnum"] },
  { field: "name", label: "Name", example: "Ana Reyes", required: true, synonyms: ["name", "consumer", "consumername", "customer", "customername", "applicant", "fullname"] },
  { field: "address", label: "Address", example: "Purok 3", synonyms: ["address", "serviceaddress", "homeaddress"] },
  { field: "contactNo", label: "Contact no.", example: "09171234567", synonyms: ["contactno", "contactnumber", "contact", "phone", "mobile", "mobileno"] },
  { field: "email", label: "Email", example: "ana@example.com", synonyms: ["email", "emailaddress"] },
  { field: "careOf", label: "Care of", example: "", synonyms: ["careof", "co"] },
  { field: "classification", label: "Classification", example: "Residential", required: true, synonyms: ["classification", "class", "rateclass", "category", "type", "consumertype"] },
  { field: "barangay", label: "Barangay", example: "Poblacion", required: true, synonyms: ["barangay", "brgy"] },
  { field: "zone", label: "Zone", example: "Zone 1", required: true, synonyms: ["zone", "zonename"] },
  { field: "route", label: "Route", example: "Route A", required: true, synonyms: ["route", "book", "routename", "bookname"] },
  { field: "sequence", label: "Reading order", example: "1", synonyms: ["sequence", "seq", "sequenceno", "readingorder", "order"] },
  { field: "state", label: "Status", example: "Active", synonyms: ["status", "state", "accountstatus"] },
  { field: "latitude", label: "Latitude", example: "9.7392", synonyms: ["latitude", "lat"] },
  { field: "longitude", label: "Longitude", example: "118.7353", synonyms: ["longitude", "long", "lng", "lon"] },
  { field: "meterNo", label: "Meter no.", example: "M-10023", synonyms: ["meterno", "meternumber", "meter", "meterserial", "serialno", "serialnumber"] },
  { field: "meterBrand", label: "Meter brand", example: "Itron", synonyms: ["meterbrand", "brand", "metermake"] },
  { field: "meterSize", label: "Meter size", example: "1/2", synonyms: ["metersize", "size"] },
  { field: "initialReading", label: "Initial reading", example: "125", synonyms: ["initialreading", "openingreading", "startreading", "startingreading", "initialrdg", "meterreading", "reading"] },
  { field: "meterInstalledDate", label: "Meter installed date", example: "2024-03-01", synonyms: ["meterinstalleddate", "installeddate", "installdate", "dateinstalled", "installationdate"] },
  { field: "openingBalance", label: "Opening balance", example: "350.50", synonyms: ["openingbalance", "balance", "arrears", "outstanding", "amountdue", "beginningbalance", "totalbalance"] },
  { field: "balanceDate", label: "Balance date", example: "2026-11-30", synonyms: ["balancedate", "balanceasof", "asof", "asofdate", "balanceasofdate"] },
];

const normalize = (header: unknown): string => String(header ?? "").toLowerCase().replace(/[^a-z0-9]/g, "");

export interface HeaderMapping {
  /** For each column of the sheet, the field it feeds, or null when it is not one we know. */
  fields: (ImportField | null)[];
  /** Headers in the sheet that were not recognised (their cells are ignored). */
  unknown: string[];
  /** Required columns the sheet does not have. */
  missing: string[];
}

export function mapHeaders(headers: unknown[]): HeaderMapping {
  const used = new Set<ImportField>();
  const unknown: string[] = [];
  const fields = headers.map((header) => {
    const key = normalize(header);
    const column = key ? COLUMNS.find((c) => !used.has(c.field) && c.synonyms.includes(key)) : undefined;
    if (!column) {
      if (key) unknown.push(String(header).trim());
      return null;
    }
    used.add(column.field);
    return column.field;
  });
  const missing = COLUMNS.filter((c) => c.required && !used.has(c.field)).map((c) => c.label);
  return { fields, unknown, missing };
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
  rows: ConsumerImportRow[];
  mapping: HeaderMapping;
  /** Lines that were entirely empty, left out. */
  blankLines: number;
}

/** Turns the sheet's cells (first line = headers) into import rows. `row` is the line number in the file. */
export function toImportRows(matrix: unknown[][]): ParsedFile {
  const [headers = [], ...lines] = matrix;
  const mapping = mapHeaders(headers);
  const rows: ConsumerImportRow[] = [];
  let blankLines = 0;

  lines.forEach((cells, index) => {
    const row: ConsumerImportRow = {
      row: index + 2,
      accountNo: null, name: null, address: null, contactNo: null, email: null, careOf: null,
      classification: null, barangay: null, zone: null, route: null, sequence: null, state: null,
      latitude: null, longitude: null,
      meterNo: null, meterBrand: null, meterSize: null, initialReading: null, meterInstalledDate: null,
      openingBalance: null, balanceDate: null,
    };
    let any = false;
    mapping.fields.forEach((field, column) => {
      if (!field) return;
      const text = cellText(cells[column]);
      if (text !== null) { row[field] = text; any = true; }
    });
    if (any) rows.push(row); else blankLines++;
  });
  return { rows, mapping, blankLines };
}

/** Reads the first sheet of an Excel or CSV file in the browser. Nothing is uploaded until the person loads it. */
export async function readSpreadsheet(file: File): Promise<ParsedFile> {
  const buffer = await file.arrayBuffer();
  const workbook = XLSX.read(buffer, { type: "array", cellDates: true });
  const sheet = workbook.Sheets[workbook.SheetNames[0]];
  if (!sheet) return { rows: [], mapping: { fields: [], unknown: [], missing: COLUMNS.filter((c) => c.required).map((c) => c.label) }, blankLines: 0 };
  const matrix = XLSX.utils.sheet_to_json<unknown[]>(sheet, { header: 1, raw: true, defval: null, blankrows: true });
  return toImportRows(matrix);
}

/** The blank file people fill in: the headers, and one example line. */
export function templateCsv(): string {
  const quote = (v: string) => (/[",\n]/.test(v) ? `"${v.replace(/"/g, '""')}"` : v);
  return [COLUMNS.map((c) => c.label), COLUMNS.map((c) => c.example)].map((line) => line.map(quote).join(",")).join("\r\n") + "\r\n";
}

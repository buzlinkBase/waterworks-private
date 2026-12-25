import { describe, expect, it } from "vitest";
import * as XLSX from "xlsx";
import { IMPORT_KINDS, type ImportKindId } from "../constants/import-kinds";
import { toBody } from "../services/import.api";
import { cellText, editCell, mapHeaders, problemSheet, readSpreadsheet, rowsWithErrors, shownColumns, toImportRows } from "./parse-file";

const columns = IMPORT_KINDS.consumers.columns;

describe("mapHeaders", () => {
  it("matches the names people use, ignoring case and punctuation", () => {
    const { fields, unknown, missing } = mapHeaders(["Account No.", "CONSUMER NAME", "brgy", "Zone", "Book", "Class", "Shoe size"], columns);
    expect(fields).toEqual(["accountNo", "name", "barangay", "zone", "route", "classification", null]);
    expect(unknown).toEqual(["Shoe size"]);
    expect(missing).toEqual([]);
  });

  it("says which required columns are missing", () => {
    expect(mapHeaders(["Name", "Zone"], columns).missing).toEqual(["Classification", "Barangay", "Route"]);
    expect(mapHeaders(["Balance"], IMPORT_KINDS["consumer-balances"].columns).missing).toEqual(["Account no."]);
    expect(mapHeaders(["Account no.", "Last reading"], IMPORT_KINDS["consumer-meters"].columns).missing).toEqual([]);
  });

  it("uses a column once, so two headers cannot feed one field", () => {
    expect(mapHeaders(["Name", "Customer"], columns).fields).toEqual(["name", null]);
  });

  it("reads the last reading under its new and old names", () => {
    for (const header of ["Last reading", "Previous reading", "Present Reading", "Initial reading"])
      expect(mapHeaders([header], columns).fields).toEqual(["initialReading"]);
    for (const header of ["Last reading date", "Meter installed date"])
      expect(mapHeaders([header], columns).fields).toEqual(["meterInstalledDate"]);
  });

  it.each(Object.keys(IMPORT_KINDS) as ImportKindId[])("knows every column of the %s file, each by its own name", (kind) => {
    const own = IMPORT_KINDS[kind].columns;
    const { fields, unknown } = mapHeaders(own.map((c) => c.label), own);
    expect(unknown).toEqual([]);
    expect(fields).toEqual(own.map((c) => c.field));
  });
});

describe("cellText", () => {
  it("writes dates the API reads, from the local calendar day", () => {
    expect(cellText(new Date(2026, 10, 30))).toBe("2026-11-30");
  });
  it("drops floating-point noise and trims text", () => {
    expect(cellText(0.1 + 0.2)).toBe("0.3");
    expect(cellText(1250.5)).toBe("1250.5");
    expect(cellText("  Ana  ")).toBe("Ana");
  });
  it("turns blanks into null", () => {
    expect(cellText("   ")).toBeNull();
    expect(cellText(null)).toBeNull();
    expect(cellText(undefined)).toBeNull();
  });
});

const sheet = [
  ["Name", "Classification", "Barangay", "Zone", "Route", "Meter No", "Balance"],
  ["Ana", "Residential", "Poblacion", "Zone 1", "Route A", "M-1", 1250.5],
  [null, null, null, null, null, null, null],
  ["Ben", "Residential", "Poblacion", "Zone 1", "Route A", null, null],
];

describe("toImportRows", () => {
  it("numbers rows by their line in the file and skips empty lines", () => {
    const { rows, blankLines } = toImportRows(sheet, columns);
    expect(rows.map((r) => [r.row, r.cells.name])).toEqual([[2, "Ana"], [4, "Ben"]]);
    expect(blankLines).toBe(1);
  });

  it("carries the cells as text", () => {
    expect(toImportRows(sheet, columns).rows[0].cells).toMatchObject({ meterNo: "M-1", openingBalance: "1250.5", route: "Route A" });
  });

  it("copes with an empty file", () => {
    expect(toImportRows([], columns).rows).toEqual([]);
  });
});

describe("readSpreadsheet", () => {
  const fileOf = (bytes: Uint8Array) => ({ arrayBuffer: () => Promise.resolve(bytes.slice().buffer) }) as unknown as File;
  const lines = [["Account no.", "Name", "Meter size", "Opening balance", "Balance date"], ["000123", "Peña, Ana", "1/2", "1,250.50", "2026-11-30"]];
  const own = [...IMPORT_KINDS["consumer-balances"].columns, { field: "meterSize", label: "Meter size" }];
  const expected = { accountNo: "000123", name: "Peña, Ana", meterSize: "1/2", balanceDate: "2026-11-30" };

  it("keeps a CSV's cells as typed", async () => {
    const csv = lines.map((l) => l.map((c) => `"${c}"`).join(",")).join("\n");
    expect((await readSpreadsheet(fileOf(new TextEncoder().encode(csv)), own)).rows[0].cells).toEqual({ ...expected, openingBalance: "1,250.50" });
    const plain = "Account no.,Meter size,Opening balance,Balance date\n000123,1/2,1250.50,2026-11-30";
    expect((await readSpreadsheet(fileOf(new TextEncoder().encode(plain)), own)).rows[0].cells).toMatchObject({ accountNo: "000123", meterSize: "1/2", balanceDate: "2026-11-30" });
  });

  it("reads the ñ of a CSV saved in the Windows alphabet", async () => {
    const bytes = Uint8Array.from("Account no.,Name\n1,Peña", (c) => c.charCodeAt(0));
    expect((await readSpreadsheet(fileOf(bytes), own)).rows[0].cells.name).toBe("Peña");
  });

  it("still reads numbers and dates of an Excel file", async () => {
    const book = XLSX.utils.book_new();
    XLSX.utils.book_append_sheet(book, XLSX.utils.aoa_to_sheet([lines[0], ["000123", "Peña, Ana", "1/2", 1250.5, new Date(2026, 10, 30)]], { cellDates: true }), "Import");
    const bytes = new Uint8Array(XLSX.write(book, { type: "array", bookType: "xlsx" }) as ArrayBuffer);
    expect((await readSpreadsheet(fileOf(bytes), own)).rows[0].cells).toEqual({ ...expected, openingBalance: "1250.5" });
  });
});

describe("fixing problem rows", () => {
  const { rows, mapping } = toImportRows(sheet, columns);
  const problems = [
    { row: 4, account: null, name: "Ben", errors: ["No such zone.", "No such route."], warnings: [] },
    { row: 2, account: null, name: "Ana", errors: [], warnings: ["Check the balance."] },
  ];

  it("changes only the corrected cell", () => {
    const after = editCell(rows, 4, "zone", " Zone 2 ");
    expect(after[1].cells).toEqual({ ...rows[1].cells, zone: "Zone 2" });
    expect(after[0]).toBe(rows[0]);
    expect(editCell(rows, 4, "zone", "")[1].cells.zone).toBeNull();
  });

  it("keeps the rows that can't load, not those with only a warning", () => {
    expect(rowsWithErrors(rows, problems).map((r) => r.row)).toEqual([4]);
  });

  it("writes a file that says what is wrong and reads back as it was", () => {
    const shown = shownColumns(columns, mapping);
    const matrix = problemSheet(rows, problems, shown);
    expect(matrix).toHaveLength(2);
    expect(matrix[1].at(-1)).toBe("No such zone. No such route.");
    const again = toImportRows(matrix, columns);
    expect(again.mapping.unknown).toEqual([]);
    expect(again.rows[0].cells).toMatchObject(rows[1].cells);
  });

  it("shows the meter and balance columns only when the file has them", () => {
    const labels = shownColumns(columns, mapping).map((c) => c.label);
    expect(labels).toContain("Meter no.");
    expect(labels).toContain("Address");
    expect(labels).not.toContain("Last reading");
  });
});

describe("toBody", () => {
  const request = { key: "k", fileName: null, skipInvalid: false, createMissingStructure: true, balanceDate: null, rows: [{ row: 2, cells: { name: "Ana" } }] };
  it("spreads a consumer row and keeps the cells of a master row", () => {
    expect(toBody(IMPORT_KINDS.consumers, request).rows).toEqual([{ row: 2, name: "Ana" }]);
    expect(toBody(IMPORT_KINDS.structure, request).rows).toEqual(request.rows);
  });
});

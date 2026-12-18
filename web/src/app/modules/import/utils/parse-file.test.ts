import { describe, expect, it } from "vitest";
import { cellText, COLUMNS, mapHeaders, templateCsv, toImportRows } from "./parse-file";

describe("mapHeaders", () => {
  it("matches the names people use, ignoring case and punctuation", () => {
    const { fields, unknown, missing } = mapHeaders(["Account No.", "CONSUMER NAME", "brgy", "Zone", "Book", "Class", "Remarks"]);
    expect(fields).toEqual(["accountNo", "name", "barangay", "zone", "route", "classification", null]);
    expect(unknown).toEqual(["Remarks"]);
    expect(missing).toEqual([]);
  });

  it("says which required columns are missing", () => {
    expect(mapHeaders(["Name", "Zone"]).missing).toEqual(["Classification", "Barangay", "Route"]);
  });

  it("uses a column once, so two headers cannot feed one field", () => {
    expect(mapHeaders(["Name", "Customer"]).fields).toEqual(["name", null]);
  });

  it("knows every column the template offers", () => {
    const { fields, unknown } = mapHeaders(COLUMNS.map((c) => c.label));
    expect(unknown).toEqual([]);
    expect(fields).toEqual(COLUMNS.map((c) => c.field));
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

describe("toImportRows", () => {
  const sheet = [
    ["Name", "Classification", "Barangay", "Zone", "Route", "Meter No", "Balance"],
    ["Ana", "Residential", "Poblacion", "Zone 1", "Route A", "M-1", 1250.5],
    [null, null, null, null, null, null, null],
    ["Ben", "Residential", "Poblacion", "Zone 1", "Route A", null, null],
  ];

  it("numbers rows by their line in the file and skips empty lines", () => {
    const { rows, blankLines } = toImportRows(sheet);
    expect(rows.map((r) => [r.row, r.name])).toEqual([[2, "Ana"], [4, "Ben"]]);
    expect(blankLines).toBe(1);
  });

  it("carries the cells as text", () => {
    const [ana] = toImportRows(sheet).rows;
    expect(ana).toMatchObject({ meterNo: "M-1", openingBalance: "1250.5", route: "Route A", accountNo: null });
  });

  it("copes with an empty file", () => {
    expect(toImportRows([]).rows).toEqual([]);
  });
});

describe("templateCsv", () => {
  it("has the headers and one example line, and quotes what needs it", () => {
    const [headers, example] = templateCsv().trim().split("\r\n");
    expect(headers.split(",")).toHaveLength(COLUMNS.length);
    expect(example).toContain("Ana Reyes");
  });
});

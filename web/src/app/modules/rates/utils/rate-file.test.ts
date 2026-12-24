import { describe, expect, it } from "vitest";
import { IMPORT_KINDS } from "@/app/modules/import/constants/import-kinds";
import { toImportRows } from "@/app/modules/import/utils/parse-file";
import { rateListsFromRows } from "./rate-file";

const classes = [{ id: "r", name: "Residential", code: "RES" }, { id: "c", name: "Commercial", code: "COM" }];
const read = (...lines: unknown[][]) =>
  rateListsFromRows(toImportRows([IMPORT_KINDS.rates.columns.map((c) => c.label), ...lines], IMPORT_KINDS.rates.columns).rows, classes);

describe("rateListsFromRows", () => {
  it("makes a price list per classification and meter size, tiers in order", () => {
    const { lists, errors } = read(["Residential", null, null, 18], ["residential", null, 10, 0, "1,150"], ["COM", "1/2", null, 25, 5]);
    expect(errors).toEqual([]);
    expect(lists).toEqual([
      { classificationId: "r", meterSize: null, tiers: [{ upTo: 10, rate: 0, fixedAmount: 1150 }, { upTo: null, rate: 18, fixedAmount: 0 }] },
      { classificationId: "c", meterSize: "1/2", tiers: [{ upTo: null, rate: 25, fixedAmount: 5 }] },
    ]);
  });

  it("says which line can't be read", () => {
    expect(read(["Nobody", null, null, 1], ["Residential", null, "ten", 1], ["Residential", null, null, null]).errors).toEqual([
      "Line 2: there is no active classification 'Nobody'.", "Line 3: Up to 'ten' is not a number.", "Line 4: Rate is required.",
    ]);
  });

  it("never turns a limit into no limit, nor accepts two last tiers", () => {
    expect(read(["Residential", null, 10, 1], ["Residential", null, 20, 2]).errors).toHaveLength(1);
    expect(read(["Residential", null, null, 1], ["Residential", null, null, 2]).errors).toHaveLength(1);
    expect(read(["Residential", null, 10, 1], ["Residential", null, 10, 2], ["Residential", null, null, 3]).errors).toEqual(["Residential: two lines have the same Up to."]);
  });
});

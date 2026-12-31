import { describe, expect, it } from "vitest";
import { finishedLines } from "./charge-draft";

describe("finishedLines", () => {
  it("leaves blank lines out and trims the rest", () => {
    expect(finishedLines([{ description: " Pipes ", amount: 450 }, { description: " ", amount: null }])).toEqual([{ description: "Pipes", amount: 450 }]);
    expect(finishedLines([])).toEqual([]);
  });

  it("is not ready while a line lacks its name or amount", () => {
    expect(finishedLines([{ description: "Pipes", amount: null }])).toBeNull();
    expect(finishedLines([{ description: "Pipes", amount: 0 }])).toBeNull();
    expect(finishedLines([{ description: "", amount: 450 }])).toBeNull();
  });
});

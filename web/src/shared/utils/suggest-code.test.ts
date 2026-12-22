import { describe, expect, it } from "vitest";
import { suggestCode } from "./suggest-code";

describe("suggestCode", () => {
  it("makes an upper case code with dashes between words", () => {
    expect(suggestCode("Meter deposit")).toBe("METER-DEPOSIT");
    expect(suggestCode("  Senior   citizen (RA 9994) ")).toBe("SENIOR-CITIZEN");
  });

  it("drops accents and punctuation", () => {
    expect(suggestCode("Niño's fee!")).toBe("NINO-S-FEE");
  });

  it("cuts to the length without leaving a dash at the end", () => {
    expect(suggestCode("Connection fee for new", 15)).toBe("CONNECTION-FEE");
    expect(suggestCode("A very long name indeed here").length).toBeLessThanOrEqual(16);
  });

  it("gives nothing for a name with no letters or digits", () => {
    expect(suggestCode("  --  ")).toBe("");
  });
});

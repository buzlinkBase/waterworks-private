import { describe, expect, it } from "vitest";
import { change } from "./change";

describe("change", () => {
  it("says how much more or less", () => {
    expect(change(112.5, 100)).toBe("12.5% more than before");
    expect(change(80, 100)).toBe("20% less than before");
    expect(change(100.01, 100)).toBe("Same as before");
  });
  it("says nothing when there was nothing before", () => expect(change(100, 0)).toBeNull());
});

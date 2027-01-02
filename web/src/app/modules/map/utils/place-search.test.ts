import { describe, expect, it } from "vitest";
import { parseCoordinates, toPlace } from "./place-search";

describe("place search", () => {
  it("reads a typed latitude and longitude", () => {
    expect(parseCoordinates("10.3157, 123.8854")).toEqual([10.3157, 123.8854]);
    expect(parseCoordinates(" -10.5 123 ")).toEqual([-10.5, 123]);
    for (const text of ["Cebu City", "132 D. Padilla", "95, 10", "10, 200", "10", ""]) expect(parseCoordinates(text)).toBeNull();
  });

  it("turns a found place into numbers, with its corners", () => {
    const found = { place_id: 7, display_name: "Cebu City", lat: "10.3", lon: "123.9", boundingbox: ["10.2", "10.5", "123.7", "124.0"] };
    expect(toPlace(found)).toEqual({ id: "7", name: "Cebu City", at: [10.3, 123.9], bounds: [[10.2, 123.7], [10.5, 124]] });
    expect(toPlace({ ...found, boundingbox: undefined }).bounds).toBeNull();
  });
});

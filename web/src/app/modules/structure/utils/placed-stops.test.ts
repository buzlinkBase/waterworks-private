import { expect, it } from "vitest";
import type { RouteStop } from "../models/structure.model";
import { placedStops } from "./placed-stops";

const stop = (id: string, latitude: number | null): RouteStop => ({ id, accountNo: id, name: id, state: "Active", sequence: 10, latitude, longitude: latitude === null ? null : 123 });

it("follows the order of the list, and keeps the list's numbers when someone has no location", () => {
  const byId = new Map([stop("a", 10), stop("b", null), stop("c", 11)].map((s) => [s.id, s]));
  expect(placedStops(["c", "b", "a"], byId).map((s) => [s.id, s.place, s.at])).toEqual([["c", 1, [11, 123]], ["a", 3, [10, 123]]]);
});

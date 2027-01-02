import { expect, it } from "vitest";
import type { RouteDto } from "../models/structure.model";
import { routeChoices } from "./route-choices";

const route = (id: string, zoneId: string, isActive = true): RouteDto =>
  ({ id, zoneId, zoneName: zoneId, barangayId: "b", barangayName: "B", code: id, name: id, isActive, consumerCount: 0, sortOrder: 10 });
const routes = [route("r1", "z1"), route("old", "z1", false), route("r2", "z1"), route("r3", "z2")];

it("groups the active routes by zone and finds the ones beside the current", () => {
  const { groups, count, previous, next } = routeChoices(routes, "r2");
  expect(groups.map((g) => [g.label, g.options.map((o) => o.value)])).toEqual([["z1 · B", ["r1", "r2"]], ["z2 · B", ["r3"]]]);
  expect([count, previous?.id, next?.id]).toEqual([3, "r1", "r3"]);
});

it("keeps an inactive route while it is the current one, and stops at both ends", () => {
  expect(routeChoices(routes, "old")).toMatchObject({ count: 4, previous: { id: "r1" }, next: { id: "r2" } });
  expect(routeChoices(routes, "r1").previous).toBeUndefined();
  expect(routeChoices(routes, "r3").next).toBeUndefined();
  expect(routeChoices([], "r1")).toMatchObject({ count: 0, previous: undefined, next: undefined });
});

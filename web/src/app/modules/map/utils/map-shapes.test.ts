import { describe, expect, it } from "vitest";
import type { ConsumerMap, LatLng, MapConsumer, MapRoute } from "../models/map.model";
import { classificationColors, neighborsOf, outlineOf, shapesOf, within, zoneColors } from "./map-shapes";

const route = (id: string, zoneId: string, barangayId = "b1"): MapRoute => ({ id, name: id, zoneId, zoneName: zoneId, barangayId, barangayName: barangayId });
const consumer = (id: string, routeId: string, at: LatLng | null): MapConsumer =>
  ({ id, accountNo: id, name: id, address: null, state: "Active", classificationId: id === "b" ? "com" : "res", routeId, sequence: 10, latitude: at?.[0] ?? null, longitude: at?.[1] ?? null });

const map: ConsumerMap = {
  routes: [route("r1", "z1"), route("r2", "z1"), route("r3", "z2", "b2")],
  classifications: [{ id: "res", name: "Residential" }, { id: "com", name: "Commercial" }],
  consumers: [
    consumer("a", "r1", [10, 123]), consumer("lost", "r1", null), consumer("b", "r1", [10, 124]),
    consumer("c", "r2", [11, 124]), consumer("d", "r3", [12, 125]),
  ],
};

describe("outlineOf", () => {
  it("goes around the points and leaves out the ones inside", () => {
    const outline = outlineOf([[0, 0], [0, 4], [4, 4], [4, 0], [2, 2], [0, 2], [0, 0]]);
    expect(outline).toHaveLength(4);
    expect(outline).toEqual(expect.arrayContaining([[0, 0], [0, 4], [4, 4], [4, 0]]));
  });

  it("is empty when there is no area to draw", () => {
    expect(outlineOf([])).toEqual([]);
    expect(outlineOf([[1, 1], [2, 2]])).toEqual([]);
    expect(outlineOf([[1, 1], [2, 2], [3, 3]])).toEqual([]);
    expect(outlineOf([[1, 1], [1, 1], [1, 1]])).toEqual([]);
  });
});

describe("shapesOf", () => {
  const shapes = shapesOf(map, zoneColors(map.routes, ["red", "blue"]), classificationColors(map.classifications, ["green", "pink"], "grey"), "grey");

  it("joins a route's consumers in the order given, passing over those with no place", () => {
    expect(shapes.routes).toEqual([{ id: "r1", name: "r1", color: "red", path: [[10, 123], [10, 124]] }]);
    expect(shapes.points.map((p) => p.consumer.id)).toEqual(["a", "b", "c", "d"]);
  });

  it("colors a consumer by its classification, not its zone", () => {
    expect(shapes.points.map((p) => p.color)).toEqual(["green", "pink", "green", "green"]);
  });

  it("outlines a zone and a barangay around the consumers of all their routes", () => {
    expect(shapes.zones.map((z) => [z.id, z.outline.length])).toEqual([["z1", 3]]);
    expect(shapes.barangays.map((b) => b.id)).toEqual(["b1"]);
  });
});

it("keeps only what is inside the chosen place", () => {
  expect(within(map, {}).consumers).toHaveLength(5);
  expect(within(map, { barangayId: "b2" }).consumers.map((c) => c.id)).toEqual(["d"]);
  expect(within(map, { zoneId: "z1", routeId: "r2" }).consumers.map((c) => c.id)).toEqual(["c"]);
});

it("tells the neighbors on the route from everyone else, without the consumer itself", () => {
  const { sameRoute, others } = neighborsOf(map, "r1", "a");
  expect(sameRoute.map((n) => n.name)).toEqual(["b"]);
  expect(others.map((n) => n.name)).toEqual(["c", "d"]);
  expect(neighborsOf(undefined)).toEqual({ sameRoute: [], others: [] });
});

it("never gives two classifications the same color of the palette", () => {
  expect([...classificationColors(["a", "b", "c", "d"].map((id) => ({ id, name: id })), ["red", "blue"], "grey").values()]).toEqual(["red", "blue", "grey", "grey"]);
});

it("repeats the colors when there are more zones than colors", () => {
  expect([...zoneColors([route("1", "a"), route("2", "a"), route("3", "b"), route("4", "c")], ["red", "blue"]).values()]).toEqual(["red", "blue", "red"]);
});

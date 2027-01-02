import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { PlaceFilter } from "./place-filter";

vi.mock("./use-report-catalog", () => {
  const route = (id: string, name: string, zoneId: string, barangayName: string) => ({ id, name, zoneId, zoneName: "Zone 1", barangayName });
  return { useReportRoutes: () => ({ data: [route("a", "Route A", "z1", "Poblacion"), route("b", "Route B", "z1", "Poblacion"), route("c", "Route A", "z2", "San Jose")], isLoading: false, isError: false }) };
});

let root: Root;
const onChange = vi.fn();
beforeEach(() => {
  vi.clearAllMocks();
  vi.stubGlobal("IS_REACT_ACT_ENVIRONMENT", true);
  vi.stubGlobal("matchMedia", (media: string) => ({ media, matches: false, addListener() {}, removeListener() {}, addEventListener() {}, removeEventListener() {} }));
  vi.stubGlobal("ResizeObserver", class { observe() {} unobserve() {} disconnect() {} });
  root = createRoot(document.body.appendChild(document.createElement("div")));
});
afterEach(() => {
  act(() => root.unmount());
  document.body.innerHTML = "";
  vi.unstubAllGlobals();
});

const openList = async (index: number) => {
  await act(async () => { document.querySelectorAll("input")[index].dispatchEvent(new MouseEvent("mousedown", { bubbles: true })); });
  return [...document.querySelectorAll<HTMLElement>(".ant-select-item-option")];
};

it("tells apart zones of the same name, and lets go of the route when the zone changes", async () => {
  await act(async () => root.render(<PlaceFilter zoneId="z1" routeId="a" onChange={onChange} />));
  const zones = await openList(0);
  expect(zones.map((o) => o.textContent)).toEqual(["Zone 1, Poblacion", "Zone 1, San Jose"]);
  await act(async () => zones[1].click());
  expect(onChange).toHaveBeenCalledWith({ zoneId: "z2", routeId: undefined });
});

it("offers only the routes of the zone", async () => {
  await act(async () => root.render(<PlaceFilter zoneId="z1" onChange={onChange} />));
  expect((await openList(1)).map((o) => o.textContent)).toEqual(["Route A", "Route B"]);
});

it("brings the zone of a route chosen first", async () => {
  await act(async () => root.render(<PlaceFilter onChange={onChange} />));
  const routes = await openList(1);
  expect(routes).toHaveLength(3);
  await act(async () => routes[2].click());
  expect(onChange).toHaveBeenCalledWith({ zoneId: "z2", routeId: "c" });
});

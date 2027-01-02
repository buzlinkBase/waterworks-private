import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import type { Crew } from "../models/maintenance.model";
import { maintenanceApi } from "../services/maintenance.api";
import { CrewModal } from "./crew-tab";

vi.mock("@onepunch/ui/components/permission-gate/permission-gate", () => ({ PermissionGate: ({ children }: { children: React.ReactNode }) => children }));

const ana = { employeeId: null, userId: "u-ana", name: "Ana Reyes", isLeader: true, hourlyRate: 90, hasLeft: false };
const crew: Crew = { id: "c1", name: "Team A", notes: null, isActive: true, openJobs: 0, members: [ana] };

let root: Root;
beforeEach(() => {
  vi.stubGlobal("IS_REACT_ACT_ENVIRONMENT", true);
  // jsdom has neither, and antd asks for them.
  vi.stubGlobal("matchMedia", (media: string) => ({ media, matches: false, addListener() {}, removeListener() {}, addEventListener() {}, removeEventListener() {} }));
  vi.stubGlobal("ResizeObserver", class { observe() {} unobserve() {} disconnect() {} });
  root = createRoot(document.body.appendChild(document.createElement("div")));
});
afterEach(() => {
  act(() => root.unmount());
  document.body.innerHTML = "";
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

const settle = () => new Promise((done) => setTimeout(done, 300));
const options = () => [...document.querySelectorAll<HTMLElement>(".ant-select-item-option")];

it("puts an employee from Admin in the crew, and doesn't offer who is already in it", async () => {
  vi.spyOn(maintenanceApi, "crewCandidates").mockResolvedValue({
    note: null, people: [{ employeeId: "e-ana", userId: "u-ana", name: "Ana Reyes", employeeNo: "E-1" }, { employeeId: "e-ben", userId: null, name: "Ben Cruz", employeeNo: "E-2" }],
  });
  const save = vi.spyOn(maintenanceApi, "saveCrew").mockResolvedValue(crew);
  await act(async () => { root.render(<QueryClientProvider client={new QueryClient()}><CrewModal editing={crew} onClose={() => {}} /></QueryClientProvider>); await settle(); });

  await act(async () => { document.querySelector(".ant-select")!.dispatchEvent(new MouseEvent("mousedown", { bubbles: true })); await settle(); });
  expect(options().map((o) => o.textContent)).toEqual(["Ben CruzE-2"]);
  await act(async () => { options()[0].click(); await settle(); });
  await act(async () => { [...document.querySelectorAll("button")].find((b) => b.textContent === "Save")!.click(); await settle(); });

  expect(save.mock.calls[0][1].members).toEqual([ana, { employeeId: "e-ben", userId: null, name: "Ben Cruz", isLeader: false, hourlyRate: 0, hasLeft: false }]);
});

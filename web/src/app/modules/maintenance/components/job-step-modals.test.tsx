import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import type { Crew, JobOrderDetail } from "../models/maintenance.model";
import { jobApi, maintenanceApi } from "../services/maintenance.api";
import { AssignModal, FinishModal } from "./job-step-modals";

const access = vi.hoisted(() => ({ allowed: true }));
vi.mock("@onepunch/ui/components/permission-gate/permission-gate", () => ({ PermissionGate: ({ children }: { children: React.ReactNode }) => (access.allowed ? children : null) }));

const detail = { job: { id: "j1", jobNumber: "JO-000001", status: "Ready", crewId: null, technicianEmployeeId: null, technicianUserId: null, technicianName: null, scheduledOn: null } } as unknown as JobOrderDetail;
const crew = (id: string, name: string) => ({ id, name, notes: null, isActive: true, members: [], openJobs: 0 }) as Crew;

let root: Root;
let crews: Crew[];
beforeEach(async () => {
  vi.stubGlobal("IS_REACT_ACT_ENVIRONMENT", true);
  // jsdom has neither, and antd and the table ask for them.
  vi.stubGlobal("matchMedia", (media: string) => ({ media, matches: false, addListener() {}, removeListener() {}, addEventListener() {}, removeEventListener() {} }));
  vi.stubGlobal("ResizeObserver", class { observe() {} unobserve() {} disconnect() {} });
  crews = [crew("c1", "Team A")];
  vi.spyOn(maintenanceApi, "crewCandidates").mockResolvedValue({ people: [{ employeeId: "e1", userId: null, name: "Ben Cruz", employeeNo: "E-001" }], note: null });
  vi.spyOn(maintenanceApi, "crews").mockImplementation(async () => [...crews]);
  root = createRoot(document.body.appendChild(document.createElement("div")));
});
afterEach(() => {
  act(() => root.unmount());
  document.body.innerHTML = "";
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
});

const settle = () => new Promise((done) => setTimeout(done, 300));
const dialog = (title: string) => [...document.querySelectorAll<HTMLElement>('[role="dialog"]')].find((d) => d.textContent!.includes(title))!;
const button = (text: string, within: ParentNode = document) => [...within.querySelectorAll("button")].find((b) => b.textContent === text);
const press = (b?: HTMLElement) => act(async () => { b!.click(); await settle(); });

async function openCrews() {
  await act(async () => { root.render(<QueryClientProvider client={new QueryClient()}><AssignModal detail={detail} open onClose={() => {}} /></QueryClientProvider>); await settle(); });
  await act(async () => { document.querySelector(".ant-select")!.dispatchEvent(new MouseEvent("mousedown", { bubbles: true })); await settle(); });
  expect(document.querySelector(".ant-select-dropdown")!.textContent).toContain("Team A");
}

it("adds a crew without leaving the job, and assigns it", async () => {
  access.allowed = true;
  vi.spyOn(maintenanceApi, "saveCrew").mockImplementation(async (_, body) => { const added = crew("c2", body.name); crews.push(added); return added; });
  const assign = vi.spyOn(jobApi, "assign").mockResolvedValue(detail);
  await openCrews();

  await press(button("Add a crew"));
  const name = dialog("Add crew").querySelector<HTMLInputElement>('input[placeholder="Repair team A"]')!;
  await act(async () => {
    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!.call(name, "Team B");
    name.dispatchEvent(new Event("input", { bubbles: true }));
  });
  await press(button("Save", dialog("Add crew")));
  expect(dialog("Assign JO-000001").textContent).toContain("Team B");

  await press(button("Save", dialog("Assign JO-000001")));
  expect(assign).toHaveBeenCalledWith("j1", expect.objectContaining({ crewId: "c2" }));
});

it("gives the job to an employee from Admin, and takes it back", async () => {
  access.allowed = true;
  const assign = vi.spyOn(jobApi, "assign").mockResolvedValue(detail);
  await openCrews();
  await act(async () => { document.querySelectorAll(".ant-select")[1].dispatchEvent(new MouseEvent("mousedown", { bubbles: true })); await settle(); });
  const option = [...document.querySelectorAll<HTMLElement>(".ant-select-item-option")].find((o) => o.textContent!.includes("Ben Cruz"))!;
  expect(option.textContent).toContain("E-001");
  await press(option);
  expect(dialog("Assign JO-000001").textContent).toContain("Ben Cruz");
  await press(button("Save", dialog("Assign JO-000001")));
  expect(assign).toHaveBeenLastCalledWith("j1", expect.objectContaining({ technicianEmployeeId: "e1", technicianUserId: null }));

  await press(dialog("Assign JO-000001").querySelector<HTMLElement>(".ant-select-clear")!);
  await press(button("Save", dialog("Assign JO-000001")));
  expect(assign).toHaveBeenLastCalledWith("j1", expect.objectContaining({ technicianEmployeeId: null, technicianUserId: null }));
});

it("doesn't offer it to someone who may not manage the crews", async () => {
  access.allowed = false;
  await openCrews();
  expect(button("Add a crew")).toBeUndefined();
});

it("asks what the job used, starting from the crew and the hours it took", async () => {
  access.allowed = true;
  const member = (name: string, hourlyRate: number) => ({ employeeId: null, userId: null, name, isLeader: false, hourlyRate, hasLeft: false });
  crews = [{ ...crew("c1", "Team A"), members: [member("Ben Cruz", 90), member("Carla Santos", 80)] }];
  const startedAt = new Date(Date.now() - 2 * 3_600_000).toISOString();
  const working = { job: { ...detail.job, status: "InProgress", kind: "Preventive", crewId: "c1", startedAt, holdHours: 0 }, tasks: [], lines: [], cause: null, actionTaken: "Cleaned it", waterLost: null, meterNo: null } as unknown as JobOrderDetail;
  vi.spyOn(maintenanceApi, "rules").mockResolvedValue({ causes: [] } as never);
  vi.spyOn(maintenanceApi, "materials").mockResolvedValue([]);
  const finish = vi.spyOn(jobApi, "finish").mockResolvedValue(working);
  await act(async () => { root.render(<QueryClientProvider client={new QueryClient()}><FinishModal detail={working} open onClose={() => {}} /></QueryClientProvider>); await settle(); });
  await act(settle); // the crew has arrived
  await press(button("Work is done"));
  expect(finish.mock.calls[0][1].lines).toEqual([
    expect.objectContaining({ kind: "Labor", description: "Ben Cruz", unitCost: 90, used: 2 }),
    expect.objectContaining({ kind: "Labor", description: "Carla Santos", unitCost: 80, used: 2 }),
  ]);
});

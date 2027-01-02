import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { readingApi } from "../services/reading.api";
import type { ReadingFind, SheetRow } from "../models/reading.model";
import ReadingEntry from "./reading-entry";

vi.mock("@tanstack/react-router", () => ({ Link: ({ children }: { children: React.ReactNode }) => children }));
vi.mock("@onepunch/core/subscription/hooks/use-company-closed", () => ({ useCompanyClosed: () => false }));
vi.mock("@/shared/components/page-header", () => ({ PageHeader: () => null }));
vi.mock("../services/reading.api", () => ({ readingApi: { periods: vi.fn(), routes: vi.fn(), sheet: vi.fn(), find: vi.fn(), capture: vi.fn() } }));

const row = (id: string, name: string, state: SheetRow["state"] = "None"): SheetRow => ({
  consumerId: id, accountNo: id, name, address: null, sequence: 10, meterNo: `M-${id}`, meterSize: null, assignmentId: id, hasMeter: true,
  previousReading: 100, averageConsumption: null, readingId: null, currentReading: null, consumption: null, state, flags: [],
  remarks: null, unreadReason: null, rejectionReason: null, routeName: "San Roque · Zone 9 · Route Z",
});
const answer = (...rows: SheetRow[]): ReadingFind => ({ period: { id: "p", name: "March 2027", isLocked: false }, rows, more: false });

let root: Root;
beforeEach(() => {
  vi.clearAllMocks();
  vi.stubGlobal("IS_REACT_ACT_ENVIRONMENT", true);
  // jsdom has neither, and antd and the table ask for them.
  vi.stubGlobal("matchMedia", (media: string) => ({ media, matches: false, addListener() {}, removeListener() {}, addEventListener() {}, removeEventListener() {} }));
  vi.stubGlobal("ResizeObserver", class { observe() {} unobserve() {} disconnect() {} });
  root = createRoot(document.body.appendChild(document.createElement("div")));
  vi.mocked(readingApi.periods).mockResolvedValue([{ id: "p", name: "March 2027", isLocked: false }] as never);
  vi.mocked(readingApi.routes).mockResolvedValue([]);
});
afterEach(() => {
  act(() => root.unmount());
  document.body.innerHTML = "";
  vi.unstubAllGlobals();
});

// What is set inside act shows when it ends, so each wait for an answer is an act of its own.
const settle = async () => { for (let i = 0; i < 3; i++) await act(() => new Promise((done) => setTimeout(done, 30))); };
const box = (label: string) => document.querySelector<HTMLInputElement>(`input[aria-label="${label}"]`)!;
const type = (input: HTMLInputElement, text: string) => act(async () => {
  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!.call(input, text);
  input.dispatchEvent(new Event("input", { bubbles: true }));
});
const enter = async (input: HTMLInputElement) => {
  await act(async () => {
    input.dispatchEvent(new KeyboardEvent("keydown", { key: "Enter", bubbles: true }));
    input.dispatchEvent(new KeyboardEvent("keyup", { key: "Enter", bubbles: true }));
  });
  await settle();
};

it("searches without a route: Enter opens the first one that can be read, and saving goes back to the search", async () => {
  vi.mocked(readingApi.find).mockResolvedValue(answer(row("1", "Done Cruz", "Approved"), row("2", "Gib Cruz")));
  vi.mocked(readingApi.capture).mockResolvedValue([{ consumerId: "2", accountNo: "2", readingId: "r", state: "Entered", previousReading: 100, currentReading: 120, consumption: 20, flags: [], error: null }]);
  await act(async () => root.render(<QueryClientProvider client={new QueryClient()}><ReadingEntry /></QueryClientProvider>));
  await settle();

  const search = box("Search all routes");
  await type(search, "cruz");
  await enter(search);

  expect(readingApi.find).toHaveBeenCalledWith("p", "cruz");
  expect(readingApi.sheet).not.toHaveBeenCalled();
  expect(document.body.textContent).toContain("San Roque · Zone 9 · Route Z");
  const reading = box("Reading for Gib Cruz");
  expect(document.activeElement).toBe(reading);

  await type(reading, "120");
  await enter(reading);
  expect(readingApi.capture).toHaveBeenCalledWith("p", [{ consumerId: "2", currentReading: 120, unreadReason: null }]);
  expect(document.activeElement).toBe(search);
  expect(readingApi.find).toHaveBeenCalledTimes(1); // saving keeps the rows where they are
});

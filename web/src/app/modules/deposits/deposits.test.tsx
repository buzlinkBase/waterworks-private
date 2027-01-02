import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import DepositsPage from "./deposits";

const { openFile } = vi.hoisted(() => ({ openFile: vi.fn() }));
vi.mock("@tanstack/react-router", () => ({ Link: ({ children }: { children: React.ReactNode }) => children }));
vi.mock("@onepunch/ui/components/permission-gate/permission-gate", () => ({ PermissionGate: ({ children }: { children: React.ReactNode }) => children }));
vi.mock("@onepunch/core/http/http-client", () => ({
  default: {
    getUnwrapped: async () => ({
      totalHeld: 0, totalNotPaid: 0, rows: [], totalAdvance: 800,
      advances: [{ consumerId: "c", accountNo: "000001", consumerName: "Juan Cruz", routeName: "R1", held: 800, lastPaidOn: "2026-12-18", lastReceiptNo: "OR-7" }],
    }),
  },
}));
vi.mock("@/app/modules/import/components/import-button", () => ({ ImportButton: () => null }));
vi.mock("@/shared/components/page-header", () => ({ PageHeader: ({ actions }: { actions: React.ReactNode }) => actions }));
vi.mock("@/shared/hooks/use-currency", () => ({ useCurrency: () => "PHP" }));
vi.mock("@/shared/utils/open-file", () => ({ openFile }));

let root: Root;
beforeEach(() => {
  vi.stubGlobal("IS_REACT_ACT_ENVIRONMENT", true);
  // jsdom has neither, and antd and the table ask for them.
  vi.stubGlobal("matchMedia", (media: string) => ({ media, matches: false, addListener() {}, removeListener() {}, addEventListener() {}, removeEventListener() {} }));
  vi.stubGlobal("ResizeObserver", class { observe() {} unobserve() {} disconnect() {} });
  root = createRoot(document.body.appendChild(document.createElement("div")));
});
afterEach(() => {
  act(() => root.unmount());
  document.body.innerHTML = "";
  vi.unstubAllGlobals();
});

it("lists and exports advance payments when there are no deposits", async () => {
  await act(async () => root.render(<QueryClientProvider client={new QueryClient()}><DepositsPage /></QueryClientProvider>));
  // The data arrives only after the first render is done.
  await act(async () => { await new Promise((done) => setTimeout(done, 100)); });
  const exportButton = () => [...document.querySelectorAll("button")].find((b) => b.textContent?.includes("Export"))!;
  expect(document.body.textContent).toContain("Deposits (0)");
  expect(exportButton().disabled).toBe(true);

  const tab = [...document.querySelectorAll<HTMLElement>('[role="tab"]')].find((t) => t.textContent === "Advance payments (1)")!;
  await act(async () => tab.click());
  expect(document.body.textContent).toContain("Juan Cruz · 000001");
  expect(document.body.textContent).toContain("Receipt OR-7");

  await act(async () => exportButton().click());
  expect(openFile).toHaveBeenCalledWith(expect.stringMatching(/deposits\/advances\/export$/), { download: "advance-payments.xlsx" });
});

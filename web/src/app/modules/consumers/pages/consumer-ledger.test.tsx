import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import ConsumerLedger from "./consumer-ledger";

const { openFile, asked } = vi.hoisted(() => ({ openFile: vi.fn(), asked: vi.fn() }));
vi.mock("@tanstack/react-router", () => ({ Link: ({ children }: { children: React.ReactNode }) => children, useParams: () => ({ id: "c1" }) }));
vi.mock("@onepunch/ui/components/permission-gate/permission-gate", () => ({ PermissionGate: ({ children }: { children: React.ReactNode }) => children }));
vi.mock("@onepunch/core/http/http-client", () => ({
  default: {
    getUnwrapped: async (url: string, options?: { params: unknown }) => {
      if (!url.endsWith("/ledger")) return { id: "c1", accountNo: "000001", name: "Juan Cruz", balance: 300 };
      asked(options?.params);
      return { items: [{ id: "e", entryDate: "2027-01-03", kind: "EarlyPayment", description: "Discount for B-3", reference: "B-3", debit: 0, credit: 25 }], total: 60, page: 1, pageSize: 25 };
    },
  },
}));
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

/** Waits, letting React work, until what is checked holds. */
async function until(check: () => void) {
  for (let left = 60; ; left--) {
    try { return check(); } catch (e) { if (left === 0) throw e; }
    await act(async () => { await new Promise((done) => setTimeout(done, 50)); });
  }
}

it("asks for the filtered entries from the first page, and exports the same ones", async () => {
  await act(async () => root.render(<QueryClientProvider client={new QueryClient()}><ConsumerLedger /></QueryClientProvider>));
  await until(() => expect(document.body.textContent).toContain("60 entries"));
  await until(() => expect(document.body.textContent).toContain("000001 · Juan Cruz"));
  expect(document.body.textContent).toContain("Early payment");

  await act(async () => document.querySelector<HTMLElement>(".ant-pagination-item-2 a")!.click());
  await until(() => expect(asked).toHaveBeenLastCalledWith(expect.objectContaining({ page: 2 })));

  const input = document.querySelector<HTMLInputElement>('input[placeholder^="Description"]')!;
  await act(async () => {
    Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!.call(input, "B-3");
    input.dispatchEvent(new Event("input", { bubbles: true }));
  });
  await act(async () => document.querySelector<HTMLElement>(".ant-input-search-btn")!.click());
  await until(() => expect(asked).toHaveBeenLastCalledWith(expect.objectContaining({ search: "B-3", page: 1 })));

  await act(async () => [...document.querySelectorAll("button")].find((b) => b.textContent?.includes("Export"))!.click());
  expect(openFile).toHaveBeenCalledWith(expect.stringMatching(/exports\/ledger\/c1\?search=B-3$/), { download: "ledger-000001.xlsx" });
}, 15_000);

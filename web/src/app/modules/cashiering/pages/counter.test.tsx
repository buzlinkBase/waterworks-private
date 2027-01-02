import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import Counter from "./counter";

const item = (id: string, open: number) => ({ ledgerEntryId: id, date: "2027-01-31", description: id, reference: `B-${id}`, charged: open, open, billId: id, isPenalty: id === "Penalty", earlyDiscount: 0, earlyUntil: null });
const receive = vi.hoisted(() => vi.fn());
const extra = vi.hoisted(() => ({ items: [] as unknown[], searching: false }));

vi.mock("@onepunch/core/hooks/use-has-permission", () => ({ useHasPermission: () => false }));
vi.mock("@/shared/hooks/use-currency", () => ({ useCurrency: () => "PHP" }));
vi.mock("@/shared/components/page-header", () => ({ PageHeader: () => null }));
vi.mock("@/app/modules/billing/components/bill-link", () => ({ BillLink: ({ billId, children }: { billId: string; children: React.ReactNode }) => <a data-bill={billId}>{children}</a> }));
vi.mock("../components/close-session-modal", () => ({ CloseSessionModal: () => null }));
vi.mock("../hooks/use-cashiering-queries", () => ({
  useMySession: () => ({ data: { openingFloat: 0, payments: 0, cashCollected: 0, expectedCash: 0 } }),
  useLookup: (_: string, all: boolean, page: number) => ({ isPlaceholderData: extra.searching, data: { total: all ? 12 : 2, page, pageSize: 10, items: (page === 2 ? ["d"] : ["c", "d"]).map((id) => ({ id, name: id === "c" ? "Ana" : "Ben", accountNo: id, address: null, meterNo: null, balance: 933.06 })) } }),
  useDue: (id: string) => ({ data: { name: id === "c" ? "Ana" : "Ben", accountNo: "000001", state: "Active", balance: 933.06, advanceCredit: 0, openItems: [item("December", 100), item("January", 378), item("February", 455.06), ...extra.items] } }),
  useChannels: () => ({ data: [{ id: "cash", name: "Cash", isCash: true, isBiller: false }] }),
  useReceive: () => ({ mutateAsync: receive, isPending: false }),
  useOpenSession: () => ({}),
}));

// jsdom has no matchMedia, which antd's responsive parts ask for.
vi.stubGlobal("matchMedia", (media: string) => ({ media, matches: false, addListener() {}, removeListener() {}, addEventListener() {}, removeEventListener() {} }));

let host: HTMLElement;
let root: Root;
const box = (label: string) => host.querySelector<HTMLInputElement>(`input[aria-label="${label}"]`)!;
const click = (el: HTMLElement) => act(async () => el.click());
const ticks = () => ["December", "January", "February"].map((m) => box(`Pay ${m}`).checked);
const amount = () => host.querySelector<HTMLInputElement>('input[role="spinbutton"]')!.value;

const searchBox = () => host.querySelector<HTMLInputElement>('input[placeholder^="Name"]')!;
const type = (input: HTMLInputElement, text: string) => act(async () => {
  Object.getOwnPropertyDescriptor(HTMLInputElement.prototype, "value")!.set!.call(input, text);
  input.dispatchEvent(new Event("input", { bubbles: true }));
});
const press = (input: HTMLElement, key: string) => act(async () => { input.dispatchEvent(new KeyboardEvent("keydown", { key, bubbles: true, cancelable: true })); });

beforeEach(async () => {
  receive.mockReset();
  extra.items = [];
  extra.searching = false;
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  receive.mockResolvedValue({ receiptNumber: "1", amount: 478, consumerName: "Ana", advanceAmount: 0, earlyPaymentCredit: 0 });
  host = document.body.appendChild(document.createElement("div"));
  root = createRoot(host);
  await act(async () => root.render(<Counter />));
  await type(searchBox(), "an");
  await click(host.querySelector<HTMLElement>(".ant-list-item")!);
});
afterEach(async () => { await act(async () => root.unmount()); host.remove(); });

it("ticks the older bills too, and unticks the newer ones", async () => {
  await click(box("Pay February"));
  expect([ticks(), amount(), box("Pay all").checked]).toEqual([[true, true, true], "933.06", true]);
  await click(box("Pay January"));
  expect([ticks(), amount(), box("Pay all").checked]).toEqual([[true, false, false], "100.00", false]);
  await click(box("Pay December"));
  expect([ticks(), amount()]).toEqual([[false, false, false], ""]);
  await click(box("Pay all"));
  expect(amount()).toBe("933.06");
});

it("receives one payment for the ticked bills", async () => {
  await click(box("Pay January"));
  await click(host.querySelector<HTMLElement>('button[type="submit"]')!);
  await vi.waitFor(() => expect(receive).toHaveBeenCalledOnce());
  expect(receive.mock.calls[0][0]).toMatchObject({ consumerId: "c", channelId: "cash", amount: 478 });
});

it("half-ticks a bill the amount only partly pays, and a click pays the rest", async () => {
  const input = host.querySelector<HTMLInputElement>('input[role="spinbutton"]')!;
  await type(input, "150");
  const half = () => box("Pay January").closest(".ant-checkbox")!.classList.contains("ant-checkbox-indeterminate");
  expect([ticks(), half()]).toEqual([[true, false, false], true]);
  await click(box("Pay January"));
  expect([ticks(), half(), amount()]).toEqual([[true, true, false], false, "478.00"]);
});

it("says so when only a penalty is left unpaid", async () => {
  extra.items = [{ ...item("Penalty", 22.75), billId: "b", earlyDiscount: 78.75, earlyUntil: "2027-03-31" }];
  await click(box("Pay January"));
  expect(host.textContent).not.toContain("left unpaid");
  await click(box("Pay February"));
  expect(host.textContent).toContain("22.75 in penalties is left unpaid.");
  expect(host.textContent).toContain("78.75 early payment discount");
  await click(box("Pay Penalty"));
  expect(host.textContent).not.toContain("left unpaid");
});

const amountBox = () => host.querySelector<HTMLInputElement>('input[role="spinbutton"]');

it("finds and opens a consumer with the keyboard alone, and goes back with Escape", async () => {
  await type(searchBox(), "");
  expect([host.querySelectorAll(".ant-list-item").length, amountBox()]).toEqual([0, null]);
  await type(searchBox(), "be");
  await press(searchBox(), "ArrowDown");
  await press(searchBox(), "ArrowDown");
  await press(searchBox(), "Enter");
  expect(host.querySelector('[aria-current="true"]')!.textContent).toContain("Ben");
  expect(document.activeElement).toBe(amountBox());
  await press(amountBox()!, "Escape");
  expect(document.activeElement).toBe(searchBox());
  await press(searchBox(), "ArrowUp");
  await press(searchBox(), "Enter");
  expect(host.querySelector('[aria-current="true"]')!.textContent).toContain("Ana");
});

it("never opens a consumer of the last search while the new one is still loading", async () => {
  await type(searchBox(), "");
  extra.searching = true;
  await type(searchBox(), "be");
  await press(searchBox(), "Enter");
  expect(amountBox()).toBeNull();
});

it("goes back to the search after a payment, and shows each bill's number", async () => {
  expect(host.querySelector('[data-bill="January"]')!.textContent).toBe("B-January");
  await click(box("Pay January"));
  await click(host.querySelector<HTMLElement>('button[type="submit"]')!);
  await vi.waitFor(() => expect(amountBox()).toBeNull());
  expect(document.activeElement).toBe(searchBox());
});

it("shows all consumers without a search, page by page", async () => {
  await type(searchBox(), "");
  const rows = () => host.querySelectorAll(".ant-list-item").length;
  const button = (text: string) => [...host.querySelectorAll("button")].find((b) => b.textContent?.includes(text))!;
  expect(rows()).toBe(0);
  await click(button("Show all"));
  expect([rows(), document.activeElement === searchBox()]).toEqual([2, true]);
  await press(searchBox(), "PageDown");
  expect([rows(), host.querySelector(".ant-pagination-item-active")!.textContent]).toEqual([1, "2"]);
  await press(searchBox(), "Enter");
  expect(host.querySelector('[aria-current="true"]')!.textContent).toContain("Ben");
  await type(searchBox(), "b");
  expect(host.querySelector(".ant-pagination-item-active")!.textContent).toBe("1");
  await type(searchBox(), "");
  await click(button("Hide all"));
  expect(rows()).toBe(0);
});

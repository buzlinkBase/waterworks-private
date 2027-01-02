import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import PeriodList from "./period-list";

const { remove, navigate } = vi.hoisted(() => ({ remove: vi.fn(), navigate: vi.fn() }));
vi.mock("@tanstack/react-router", () => ({ useNavigate: () => navigate }));
vi.mock("@onepunch/ui/components/permission-gate/permission-gate", () => ({ PermissionGate: ({ children }: { children: React.ReactNode }) => children }));
vi.mock("@onepunch/core/subscription/hooks/use-company-closed", () => ({ useCompanyClosed: () => false }));
vi.mock("@/shared/components/page-header", () => ({ PageHeader: () => null }));
vi.mock("../hooks/use-period-queries", () => {
  const month = { year: 2026, isLocked: false, scheduledZones: 0, activeZones: 1 };
  return {
    usePeriods: () => ({ data: [{ ...month, id: "used", month: 2, name: "February 2026", canRemove: false }, { ...month, id: "unused", month: 1, name: "January 2026", canRemove: true }] }),
    useCreatePeriod: () => ({ isPending: false }),
    useRemovePeriod: () => ({ mutate: remove, isPending: false }),
  };
});

let root: Root;
beforeEach(() => {
  vi.clearAllMocks();
  vi.stubGlobal("IS_REACT_ACT_ENVIRONMENT", true);
  // jsdom has neither, and antd and the table ask for them.
  vi.stubGlobal("matchMedia", (media: string) => ({ media, matches: false, addListener() {}, removeListener() {}, addEventListener() {}, removeEventListener() {} }));
  vi.stubGlobal("ResizeObserver", class { observe() {} unobserve() {} disconnect() {} });
  const host = document.body.appendChild(document.createElement("div"));
  root = createRoot(host);
});
afterEach(() => {
  act(() => root.unmount());
  document.body.innerHTML = "";
  vi.unstubAllGlobals();
});

const click = (selector: string) => act(async () => {
  document.querySelector<HTMLElement>(selector)!.click();
  await new Promise((done) => setTimeout(done, 300));
});

it("removes an unused month once confirmed, without opening it", async () => {
  await act(async () => root.render(<PeriodList />));
  expect(document.querySelectorAll('[aria-label="Remove"]')).toHaveLength(1); // only the unused month has one

  await click('[aria-label="Remove"]');
  const popup = document.querySelector<HTMLElement>(".ant-popconfirm")!;
  expect(popup.textContent).toContain("January 2026");
  expect(remove).not.toHaveBeenCalled();

  await click(".ant-popconfirm .ant-btn-dangerous");
  expect(remove).toHaveBeenCalledWith("unused");
  expect(navigate).not.toHaveBeenCalled();
});

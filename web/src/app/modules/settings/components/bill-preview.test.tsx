import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { BillPreview } from "./bill-preview";

vi.mock("@/app/modules/billing/hooks/use-billing-queries", () => ({ BILLING_QUERY_KEY: ["billing"] }));
vi.mock("@/app/modules/billing/services/billing.api", () => ({ billingApi: { previewSettings: async () => new Blob(["x"], { type: "image/png" }) } }));
// jsdom has no matchMedia, which antd's responsive parts ask for.
vi.stubGlobal("matchMedia", (media: string) => ({ media, matches: false, addListener() {}, removeListener() {}, addEventListener() {}, removeEventListener() {} }));

let host: HTMLElement;
let root: Root;
beforeEach(() => {
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  host = document.body.appendChild(document.createElement("div"));
  root = createRoot(host);
});
afterEach(async () => { await act(async () => root.unmount()); host.remove(); });

it("opens the sample bill on the whole screen when it is clicked, and closes it", async () => {
  await act(async () => root.render(<QueryClientProvider client={new QueryClient()}><BillPreview header={null} footer={null} notice={null} /></QueryClientProvider>));
  const page = () => host.querySelector<HTMLElement>('button[aria-label="Enlarge the sample bill"]');
  await vi.waitFor(async () => { await act(async () => {}); expect(page()).toBeTruthy(); });
  expect(document.querySelector('[role="dialog"]')).toBeNull();

  await act(async () => page()!.click());
  expect(document.querySelector<HTMLImageElement>('[role="dialog"] img')!.src).toMatch(/^data:image\/png/);

  await act(async () => document.querySelector<HTMLElement>('[role="dialog"] .ant-drawer-close')!.click());
  await vi.waitFor(() => expect(document.querySelector(".ant-drawer-open")).toBeNull());
});

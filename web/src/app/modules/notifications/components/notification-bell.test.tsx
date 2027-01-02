import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { NotificationBell } from "./notification-bell";
import { notificationApi } from "../services/notification.api";

const navigate = vi.fn();
vi.mock("@tanstack/react-router", () => ({ useNavigate: () => navigate }));
vi.mock("../services/notification.api", () => ({ notificationApi: { list: vi.fn(), markRead: vi.fn() } }));

const item = { id: "n1", kind: "Job" as const, title: "Job JO-000001 was given to you", body: "Leak", path: "/my-jobs", count: 1, sentAt: "2027-01-02T10:00:00Z", isRead: false };
vi.stubGlobal("ResizeObserver", class { observe() {} unobserve() {} disconnect() {} });
let root: Root;
let host: HTMLDivElement;
const settle = () => act(async () => { await new Promise((r) => setTimeout(r, 20)); });

beforeEach(async () => {
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  vi.mocked(notificationApi.list).mockResolvedValue({ unread: 1, items: [item] });
  vi.mocked(notificationApi.markRead).mockResolvedValue({ unread: 0, items: [{ ...item, isRead: true }] });
  host = document.body.appendChild(document.createElement("div"));
  root = createRoot(host);
  await act(async () => root.render(<QueryClientProvider client={new QueryClient()}><NotificationBell /></QueryClientProvider>));
  await settle();
});
afterEach(async () => { await act(async () => root.unmount()); host.remove(); vi.clearAllMocks(); });

it("counts what is new, and opening one reads it and goes to its page", async () => {
  const bell = host.querySelector<HTMLButtonElement>("button[aria-label='Notifications, 1 new']")!;
  await act(async () => bell.click());
  await settle();
  const row = [...document.querySelectorAll("button")].find((b) => b.textContent?.includes("JO-000001"))!;
  await act(async () => row.click());
  await settle();
  expect(vi.mocked(notificationApi.markRead).mock.calls[0]?.[0]).toEqual(["n1"]);
  expect(navigate).toHaveBeenCalledWith({ to: "/my-jobs" });
  expect(host.querySelector("button[aria-label='Notifications']")).not.toBeNull();
});

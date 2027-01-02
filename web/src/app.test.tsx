import { act } from "react";
import { createRoot } from "react-dom/client";
import { App as AntdApp } from "antd";
import { createMemoryHistory, createRootRoute, createRouter } from "@tanstack/react-router";
import { expect, it, vi } from "vitest";
import App from "./app";

function Page() {
  const { modal } = AntdApp.useApp();
  return <button onClick={() => modal.confirm({ title: "Clear the record?" })}>Clear</button>;
}

vi.mock("@/app/routes/app-routes", () => ({
  default: createRouter({ routeTree: createRootRoute({ component: () => <Page /> }), history: createMemoryHistory() }),
}));

it("opens a confirmation asked for by a page", async () => {
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  const host = document.body.appendChild(document.createElement("div"));
  const root = createRoot(host);
  await act(async () => root.render(<App />));
  await vi.waitFor(() => expect(host.querySelector("button")).not.toBeNull());
  await act(async () => host.querySelector("button")!.click());
  await vi.waitFor(() => expect(document.body.textContent).toContain("Clear the record?"));
  await act(async () => root.unmount());
});

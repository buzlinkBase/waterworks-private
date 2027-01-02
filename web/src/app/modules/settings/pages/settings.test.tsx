import { act } from "react";
import { createRoot, type Root } from "react-dom/client";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import Settings from "./settings";

const state = vi.hoisted(() => ({ canEdit: true, getTools: vi.fn() }));
vi.mock("@tanstack/react-router", () => ({ useNavigate: () => vi.fn(), useParams: () => ({ section: "development" }) }));
vi.mock("@onepunch/core/hooks/use-has-permission", () => ({ useHasPermission: () => state.canEdit }));
vi.mock("@onepunch/ui/hooks/use-is-mobile", () => ({ useIsMobile: () => false }));
vi.mock("@onepunch/ui/components/section-nav/section-nav", () => ({
  SectionNav: ({ groups }: { groups: { items: { key: string; label: string }[] }[] }) => <nav>{groups.flatMap((g) => g.items).map((i) => <i key={i.key}>{i.label}</i>)}</nav>,
}));
vi.mock("@/shared/components/page-header", () => ({ PageHeader: () => null }));
vi.mock("@/app/modules/location/services/location.api", () => ({ locationApi: { getTools: state.getTools } }));
vi.mock("../components/aging-settings", () => ({ AgingSettings: () => null }));
vi.mock("../components/approval-settings", () => ({ ApprovalSettings: () => null }));
vi.mock("../components/bill-layout-settings", () => ({ BillLayoutSettings: () => <p>bill layout pane</p> }));
vi.mock("../components/catch-up-settings", () => ({ CatchUpSettings: () => null }));
vi.mock("../components/development-settings", () => ({ DevelopmentSettings: () => <p>purge pane</p> }));
vi.mock("../components/disconnection-settings", () => ({ DisconnectionSettings: () => null }));
vi.mock("../components/dispute-settings", () => ({ DisputeSettings: () => null }));
vi.mock("../components/maintenance-settings", () => ({ MaintenanceSettings: () => null }));
vi.mock("../components/transfer-settings", () => ({ TransferSettings: () => null }));

let host: HTMLElement;
let root: Root;
const open = () => act(async () => root.render(<QueryClientProvider client={new QueryClient({ defaultOptions: { queries: { retry: false } } })}><Settings /></QueryClientProvider>));

beforeEach(() => {
  (globalThis as { IS_REACT_ACT_ENVIRONMENT?: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  state.canEdit = true;
  state.getTools.mockReset();
  host = document.body.appendChild(document.createElement("div"));
  root = createRoot(host);
});
afterEach(async () => { await act(async () => root.unmount()); host.remove(); });

it("shows the purge while the server allows it", async () => {
  state.getTools.mockResolvedValue({ purgeEnabled: true });
  await open();
  await vi.waitFor(() => expect(host.textContent).toContain("purge pane"));
  expect(host.textContent).toContain("Purge and reseed");
});

it("hides the purge when the server does not allow it, even at its own address", async () => {
  state.getTools.mockResolvedValue({ purgeEnabled: false });
  await open();
  await act(async () => { await state.getTools.mock.results[0].value; });
  expect(host.textContent).toContain("bill layout pane");
  expect(host.textContent).not.toMatch(/purge/i);
});

it("hides the purge from someone who may not edit the settings", async () => {
  state.canEdit = false;
  await open();
  expect(host.textContent).not.toMatch(/purge/i);
  expect(state.getTools).not.toHaveBeenCalled();
});

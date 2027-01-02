import { useEffect, useMemo, useState } from "react";
import { Menu, Tooltip, message, type MenuProps } from "antd";
import { QuestionCircleOutlined, SearchOutlined, SettingOutlined, StarFilled, StarOutlined } from "@ant-design/icons";
import { Outlet, useNavigate, useRouterState } from "@tanstack/react-router";
import { authApi } from "@onepunch/core/auth/api/auth.api";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { stopImpersonation } from "@onepunch/core/auth/impersonation";
import { useAuthUser } from "@onepunch/core/auth/use-auth-user";
import { useApplyCompanyBrand } from "@onepunch/core/company/use-apply-company-brand";
import { redirectToAuthPage } from "@onepunch/core/auth/sign-in-redirect";
import { useTenantHub } from "@onepunch/core/signalr/use-tenant-hub";
import { useSubscriptionState } from "@onepunch/core/subscription/hooks/use-subscription-state";
import { AppShell } from "@onepunch/ui/app-shell/app-shell";
import { CompanySwitcher } from "@onepunch/ui/app-shell/company-switcher";
import { ThemeToggle } from "@onepunch/ui/app-shell/theme-toggle";
import { AppSwitcher } from "@onepunch/ui/components/app-switcher/app-switcher";
import { ConnectionStatusBanner } from "@onepunch/ui/components/connection-status-banner/connection-status-banner";
import { ImpersonationBanner } from "@onepunch/ui/components/impersonation-banner/impersonation-banner";
import { SubscriptionBanner } from "@onepunch/ui/subscription/components/subscription-banner";
import { StorageBanner } from "@onepunch/ui/subscription/components/storage-banner";
import { PlanRestrictionModal } from "@onepunch/ui/subscription/components/plan-restriction-modal";
import { TermsAcceptanceGate } from "@onepunch/ui/legal/components/terms-acceptance-gate";
import {
  canSeeNavItem,
  findNavGroup,
  findNavItem,
  SETTINGS_PATH,
  WATERWORKS_NAV,
  type NavItem,
} from "./navigation";
import { useMigration } from "@/app/modules/migration/hooks/use-migration";
import { TENANT_HUB_OPTIONS } from "./tenant-hub-options";
import { ProductGate } from "@onepunch/ui/components/product-gate/product-gate";
import { NextStep } from "./next-step";
import { AfterPageName } from "./header-slot";
import { ContextHelpDrawer } from "@/app/modules/help/components/context-help-drawer";
import { CommandPalette } from "./command-palette/command-palette";
import { collectPalettePages } from "./command-palette/palette-search";
import { MAX_PINNED_PAGES, keepAvailable } from "@/core/stores/nav-shortcuts.util";
import { useNavShortcutsStore, useUserShortcuts } from "@/core/stores/nav-shortcuts.store";

/** How long sign-out waits for the server to revoke the shared sign-in before leaving anyway. */
const LOGOUT_REVOKE_WAIT_MS = 1500;

type MenuItem = Required<MenuProps>["items"][number];

/** A group's pages as menu entries, under their section headings when they have them. */
function toMenuItems(items: NavItem[]): MenuItem[] {
  const entry = (item: NavItem) => ({ key: item.path, icon: item.icon, label: item.label });
  const sections = [...new Set(items.map((i) => i.section))];
  return sections.flatMap((section): MenuItem[] => {
    const pages = items.filter((i) => i.section === section).map(entry);
    return section ? [{ key: `section:${section}`, type: "group", label: section, children: pages }] : pages;
  });
}

/** Water Works' frame: the same side menu and header as every One Punch app. */
export function MainLayout() {
  const navigate = useNavigate();
  const user = useAuthUser();
  const pathname = useRouterState({ select: (s) => s.location.pathname });
  useTenantHub(TENANT_HUB_OPTIONS);
  // The company's brand color and badge, set on the Company page in Admin, for every app.
  useApplyCompanyBrand();
  const { lockFor } = useSubscriptionState();
  const { data: migration } = useMigration();
  const migrating = !!migration && migration.completedAt === null;

  // The menu as this person may see it: the one list the side menu, the search and the pins all read.
  const visibleGroups = useMemo(
    () =>
      WATERWORKS_NAV.map((group) => ({
        ...group,
        items: group.items.filter((item) =>
          (item.path !== "/migration" || migrating) &&
          canSeeNavItem(
            item,
            (...codes) => authStorage.hasAnyPermission(...codes),
            (feature) => !lockFor([feature]),
          ),
        ),
      })).filter((group) => group.items.length > 0),
    // eslint-disable-next-line react-hooks/exhaustive-deps -- user: re-filter on session change
    [user, lockFor, migrating],
  );

  // Pinned and recent pages, kept per signed-in person and limited to what they can still open.
  const [paletteOpen, setPaletteOpen] = useState(false);
  const [helpOpen, setHelpOpen] = useState(false);
  const userKey = user?.email;
  const pageLabels = useMemo(
    () => new Map(collectPalettePages(visibleGroups).map((p) => [p.path, p.label])),
    [visibleGroups],
  );
  const shortcuts = useUserShortcuts(userKey);
  const visitPage = useNavShortcutsStore((s) => s.visit);
  const togglePin = useNavShortcutsStore((s) => s.togglePin);
  const pinnedPaths = useMemo(() => keepAvailable(shortcuts.pinned, new Set(pageLabels.keys())), [shortcuts.pinned, pageLabels]);
  const recentPaths = useMemo(() => keepAvailable(shortcuts.recent, new Set(pageLabels.keys())), [shortcuts.recent, pageLabels]);
  const current = findNavItem(pathname);
  const group = findNavGroup(current);
  // A page with sub-pages (a consumer, a bill run) counts as its menu page for pinning and recents.
  const currentPath = current?.path;
  useEffect(() => {
    if (userKey && currentPath && pageLabels.has(currentPath)) visitPage(userKey, currentPath);
  }, [userKey, pageLabels, currentPath, visitPage]);
  const handleTogglePin = (path: string) => {
    if (userKey && !togglePin(userKey, path)) message.info(`You can pin up to ${MAX_PINNED_PAGES} pages. Unpin one to add another.`);
  };
  const currentPagePinned = !!currentPath && pinnedPaths.includes(currentPath);

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
        e.preventDefault();
        setPaletteOpen((open) => !open);
      }
    };
    window.addEventListener("keydown", onKeyDown);
    return () => window.removeEventListener("keydown", onKeyDown);
  }, []);

  const menuItems = useMemo<MenuProps["items"]>(() => {
    const groups = visibleGroups.flatMap((g): MenuItem[] => {
      const pages = toMenuItems(g.items);
      if (g.flat) return pages;
      return [{ key: g.label, icon: g.icon, label: g.label, children: pages }];
    });
    if (pinnedPaths.length === 0) return groups;
    return [
      { key: "pinned", type: "group", label: "Pinned", children: pinnedPaths.map((path) => ({ key: `pinned:${path}`, label: pageLabels.get(path), icon: <StarFilled /> })) },
      { key: "pinned-divider", type: "divider" },
      ...groups,
    ];
  }, [visibleGroups, pinnedPaths, pageLabels]);

  const [openKeys, setOpenKeys] = useState<string[]>(() =>
    group && !group.flat ? [group.label] : [],
  );
  useEffect(() => {
    // eslint-disable-next-line react-hooks/set-state-in-effect -- follow navigation
    if (group && !group.flat) setOpenKeys([group.label]);
  }, [group]);

  const crumbs = [
    ...(group && !group.flat ? [{ label: group.label }] : []),
    ...(current
      ? [{ label: current.label, path: pathname === current.path ? undefined : current.path }]
      : []),
  ];

  const signOut = async () => {
    // Ending an impersonation must not revoke the real sign-in.
    if (authStorage.isImpersonating()) {
      await stopImpersonation();
      return;
    }
    // Revokes the shared refresh cookie: every One Punch app on this browser is signed out.
    await Promise.race([
      authApi.logout().catch(() => {}),
      new Promise((resolve) => setTimeout(resolve, LOGOUT_REVOKE_WAIT_MS)),
    ]);
    authStorage.clear();
    redirectToAuthPage("/login", {}, window.location.origin);
  };

  return (
    <AppShell
      appName={import.meta.env.VITE_APP_NAME ?? "Water Works"}
      appSubtitle="Water billing"
      topBanner={<ImpersonationBanner />}
      menu={
        <Menu
          theme="light"
          mode="inline"
          inlineIndent={16}
          className="app-menu"
          selectedKeys={[current?.path ?? pathname, `pinned:${current?.path ?? pathname}`]}
          openKeys={openKeys}
          onOpenChange={setOpenKeys}
          items={menuItems}
          onClick={({ key }) => navigate({ to: key.startsWith("pinned:") ? key.slice("pinned:".length) : key })}
        />
      }
      crumbs={crumbs}
      headerActions={
        <>
          <button type="button" className="header-search" aria-label="Search pages and consumers" onClick={() => setPaletteOpen(true)}>
            <SearchOutlined />
            <span>Search…</span>
            <kbd>Ctrl K</kbd>
          </button>
          <button type="button" className="header-collapse-trigger header-search-icon" aria-label="Search pages and consumers" onClick={() => setPaletteOpen(true)}>
            <SearchOutlined />
          </button>
          <Tooltip title="Help for this screen">
            <button type="button" className="header-collapse-trigger max-md:hidden!" aria-label="Help" onClick={() => setHelpOpen(true)}>
              <QuestionCircleOutlined />
            </button>
          </Tooltip>
          <AppSwitcher current="waterworks" />
          <CompanySwitcher />
          <ThemeToggle />
          {/* Follows the menu entry: hidden from anyone the menu hides it from. On a phone the menu is the way in. */}
          {pageLabels.has(SETTINGS_PATH) && (
            <Tooltip title="Settings">
              <button type="button" className="header-collapse-trigger max-md:hidden!" aria-label="Settings" onClick={() => void navigate({ to: SETTINGS_PATH })}>
                <SettingOutlined />
              </button>
            </Tooltip>
          )}
        </>
      }
      banners={
        <>
          <ConnectionStatusBanner />
          <SubscriptionBanner />
          <StorageBanner />
        </>
      }
      onSignOut={signOut}
    >
      <ProductGate current="waterworks">
        <Outlet />
        {migrating && <NextStep />}
      </ProductGate>
      {currentPath && pageLabels.has(currentPath) && (
        <AfterPageName>
          <Tooltip title={currentPagePinned ? "Unpin from sidebar" : "Pin to top of sidebar"}>
            <button type="button" className="header-pin-trigger" aria-pressed={currentPagePinned} aria-label={currentPagePinned ? "Unpin this page" : "Pin this page"} onClick={() => handleTogglePin(currentPath)}>
              {currentPagePinned ? <StarFilled /> : <StarOutlined />}
            </button>
          </Tooltip>
        </AfterPageName>
      )}
      <CommandPalette open={paletteOpen} onClose={() => setPaletteOpen(false)} groups={visibleGroups} onNavigate={(path) => navigate({ to: path })} pinnedPaths={pinnedPaths} recentPaths={recentPaths} onTogglePin={handleTogglePin} />
      <ContextHelpDrawer open={helpOpen} onClose={() => setHelpOpen(false)} />
      <PlanRestrictionModal />
      <TermsAcceptanceGate />
    </AppShell>
  );
}

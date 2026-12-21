import { useEffect, useMemo, useState } from "react";
import { Menu, type MenuProps } from "antd";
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
  WATERWORKS_NAV,
} from "./navigation";
import { TENANT_HUB_OPTIONS } from "./tenant-hub-options";
import { ProductGate } from "@onepunch/ui/components/product-gate/product-gate";

/** How long sign-out waits for the server to revoke the shared sign-in before leaving anyway. */
const LOGOUT_REVOKE_WAIT_MS = 1500;

type MenuItem = Required<MenuProps>["items"][number];

/** Water Works' frame: the same side menu and header as every One Punch app. */
export function MainLayout() {
  const navigate = useNavigate();
  const user = useAuthUser();
  const pathname = useRouterState({ select: (s) => s.location.pathname });
  useTenantHub(TENANT_HUB_OPTIONS);
  // The company's brand color and badge, set on the Company page in Admin, for every app.
  useApplyCompanyBrand();
  const { lockFor } = useSubscriptionState();

  const menuItems = useMemo<MenuProps["items"]>(
    () =>
      WATERWORKS_NAV.flatMap((group): MenuItem[] => {
        const pages = group.items
          .filter((item) =>
            canSeeNavItem(
              item,
              (...codes) => authStorage.hasAnyPermission(...codes),
              (feature) => !lockFor([feature]),
            ),
          )
          .map((item) => ({ key: item.path, icon: item.icon, label: item.label }));
        if (pages.length === 0) return [];
        if (group.flat) return pages;
        return [{ key: group.label, icon: group.icon, label: group.label, children: pages }];
      }),
    // eslint-disable-next-line react-hooks/exhaustive-deps -- user: re-filter on session change
    [user, lockFor],
  );

  const current = findNavItem(pathname);
  const group = findNavGroup(current);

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
          selectedKeys={[current?.path ?? pathname]}
          openKeys={openKeys}
          onOpenChange={setOpenKeys}
          items={menuItems}
          onClick={({ key }) => navigate({ to: key })}
        />
      }
      crumbs={crumbs}
      headerActions={
        <>
          <AppSwitcher current="waterworks" />
          <CompanySwitcher />
          <ThemeToggle />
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
      </ProductGate>
      <PlanRestrictionModal />
      <TermsAcceptanceGate />
    </AppShell>
  );
}

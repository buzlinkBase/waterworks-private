import { useLayoutEffect, useMemo } from "react";
import { QueryClientProvider } from "@tanstack/react-query";
import { RouterProvider } from "@tanstack/react-router";
import { App as AntdApp, ConfigProvider, notification } from "antd";
import { InfoCircleOutlined } from "@ant-design/icons";
import { queryClient } from "@onepunch/core/query-client";
import {
  applyBrandCssVars,
  buildBrandPalette,
} from "@onepunch/core/theme/brand-palette";
import { useBrandStore } from "@onepunch/core/stores/brand.store";
import { useThemeStore } from "@onepunch/core/stores/theme.store";
import { NotificationProvider } from "@onepunch/ui/components/notification-provider";
import { buildAntdTheme } from "@onepunch/ui/theme/antd-theme";
import router from "@/app/routes/app-routes";

// Top center, so a pop-up never covers the header's menu on the right.
notification.config({ placement: "top" });

/** The company's look, set once in Admin: its brand color and the light/dark mode. */
export default function App() {
  const mode = useThemeStore((s) => s.mode);
  const brandColor = useBrandStore((s) => s.primaryColor);
  const palette = useMemo(
    () => buildBrandPalette(brandColor, mode),
    [brandColor, mode],
  );

  // Dark mode class and the company's brand color as CSS variables (they override index.css).
  useLayoutEffect(() => {
    const root = document.documentElement;
    root.classList.toggle("dark", mode === "dark");
    applyBrandCssVars(root, palette.cssVars);
  }, [mode, palette]);

  return (
    <ConfigProvider
      form={{ tooltip: { icon: <InfoCircleOutlined /> } }}
      theme={buildAntdTheme(palette, mode === "dark")}
    >
      <QueryClientProvider client={queryClient}>
        <NotificationProvider placement="top" />
        {/* Without this, App.useApp() in a page gives empty objects: modal.confirm and message fail. */}
        <AntdApp component={false}>
          <RouterProvider router={router} />
        </AntdApp>
      </QueryClientProvider>
    </ConfigProvider>
  );
}

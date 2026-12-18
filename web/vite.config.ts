import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";
import tailwindcss from "@tailwindcss/vite";
import path from "path";

export default defineConfig({
  plugins: [react(), tailwindcss()],
  resolve: {
    alias: { "@": path.resolve(import.meta.dirname, "./src") },
  },
  server: {
    // HRIS runs on 5173, Admin on 5174; this port must also be in the APIs' CORS origins.
    port: 5175,
    strictPort: true,
  },
  preview: { port: 5175, strictPort: true },
  // The @onepunch packages ship TypeScript that reads import.meta.env: transform them like app code.
  optimizeDeps: {
    exclude: ["@onepunch/core", "@onepunch/ui"],
    // ...but their dependencies must still be pre-bundled: one reached only through them (e.g.
    // react-markdown -> style-to-js, CommonJS) would otherwise reach the browser raw and fail.
    // Same list as platform/apps/admin/vite.config.ts; keep in step with the packages' imports.
    include: [
      "@ant-design/icons",
      "@microsoft/signalr",
      "@tanstack/react-query",
      "@tanstack/react-router",
      "antd",
      "axios",
      "dayjs",
      "dayjs/plugin/timezone",
      "dayjs/plugin/utc",
      "react-easy-crop",
      "react-markdown",
      "zustand",
      "zustand/middleware",
    ],
  },
  test: {
    name: "waterworks-web",
    environment: "jsdom",
    css: false,
  },
});

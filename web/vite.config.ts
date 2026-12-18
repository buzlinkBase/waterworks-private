import { defineConfig } from "vite";
import react from "@vitejs/plugin-react";
import path from "path";

export default defineConfig({
  plugins: [react()],
  resolve: {
    alias: { "@": path.resolve(import.meta.dirname, "./src") },
  },
  server: {
    // HRIS runs on 5173, Admin on 5174; this port must also be in the APIs' CORS origins.
    port: 5175,
    strictPort: true,
  },
  preview: { port: 5175, strictPort: true },
});

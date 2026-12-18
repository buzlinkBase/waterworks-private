import { StrictMode } from "react";
import { createRoot } from "react-dom/client";
import "./index.css";
import App from "./app";
import { startAuthSessionSync } from "@onepunch/core/auth/auth-session-sync";
import { adoptCompanyFromUrl } from "@onepunch/core/auth/adopt-company-from-url";
import { showPendingCompanyNotice } from "@onepunch/core/auth/company-notice";
import { applyPersistedTheme } from "@onepunch/core/theme/apply-persisted-theme";
import { registerServices } from "@onepunch/core/http/service-registry";
import { API_PREFIX } from "./core/http/api-url.util";

// Water Works' own service, next to the platform's: the connection banner names it when unreachable.
registerServices({
  waterworks: { prefix: API_PREFIX.waterworks, label: "Water Works" },
});

// Saved mode + company color land on <html> before the first paint.
applyPersistedTheme();

// Each tab keeps its own company; follow only a sign-out or a different account in another tab.
startAuthSessionSync();

// Opened from another app's tab: start in that tab's company (see AppSwitcher), before any route
// guard reads the session.
void adoptCompanyFromUrl().finally(() => {
  createRoot(document.getElementById("root")!).render(
    <StrictMode>
      <App />
    </StrictMode>,
  );
  // Why this tab just reloaded in another company, when it did.
  showPendingCompanyNotice();
});

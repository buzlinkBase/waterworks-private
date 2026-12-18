import { authStorage } from "@onepunch/core/auth/auth-storage";
import { refreshAccessToken } from "@onepunch/core/auth/auth-refresh";
import { resolveTenantDestination } from "@onepunch/core/auth/tenant-routing";
import { redirectToAuthPage } from "@onepunch/core/auth/sign-in-redirect";
import { productUrl } from "@onepunch/core/products/products";

/** Keeps the router waiting while the browser leaves for another app. */
const leaving = () => new Promise<never>(() => {});

/**
 * Signing in and choosing a company happen in the Admin app, never here. A person already signed in
 * (here, or in another One Punch app: the refresh cookie is shared) just continues; anyone else goes
 * to Admin's sign-in page with this page to come back to. A person who must still pick or create a
 * company is sent to that Admin page the same way.
 */
export async function ensureSignedIn(returnTo: string): Promise<void> {
  if (!authStorage.getToken() || authStorage.isAccessTokenExpired()) {
    try {
      await refreshAccessToken(true);
    } catch {
      // A rejected session already left for the sign-in page; anything else (offline, a 5xx) goes there now.
      if (!authStorage.getToken()) redirectToAuthPage("/login", {}, returnTo);
      return leaving();
    }
  }
  const destination = await resolveTenantDestination();
  if (destination) {
    redirectToAuthPage(destination, {}, returnTo);
    return leaving();
  }
}

/**
 * Opens a page that lives in the Admin app (billing, the emailed links, ...) there: same path and
 * query. The shared components (plan banners, storage banner) link to these paths.
 */
export function leaveForAdmin(href: string): Promise<never> {
  const url = productUrl("admin", href);
  if (!url) {
    throw new Error("VITE_PRODUCT_URL_ADMIN is not set: this page is served by the Admin app.");
  }
  window.location.replace(url);
  return leaving();
}

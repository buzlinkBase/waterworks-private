import { PLATFORM_API_PREFIX } from "@onepunch/core/http/api-url.util";

export { buildApiUrl, buildHubUrl } from "@onepunch/core/http/api-url.util";

/** Every service Water Works calls: the platform's (auth, tenants, notifications) plus its own. */
export const API_PREFIX = {
  ...PLATFORM_API_PREFIX,
  waterworks: import.meta.env.VITE_PREFIX_WATERWORKS,
} as const;

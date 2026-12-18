import type { QueryKey } from "@tanstack/react-query";
import type { TenantHubOptions } from "@onepunch/core/signalr/use-tenant-hub";
import { SUBSCRIPTION_QUERY_KEY } from "@onepunch/core/subscription/hooks/use-subscription-queries";
import { SUPPORT_CONTACT_QUERY_KEY } from "@onepunch/ui/hooks/use-support-contact";
import { TERMS_QUERY_KEY } from "@onepunch/ui/legal/hooks/use-terms-queries";

const ENTITLEMENTS_KEY: QueryKey = [...SUBSCRIPTION_QUERY_KEY, "entitlements"];

/** What Water Works refreshes on the company hub's pushes (same topics as every app). */
export const TENANT_HUB_OPTIONS: TenantHubOptions = {
  platformTopicKeys: {
    Terms: [TERMS_QUERY_KEY, ENTITLEMENTS_KEY],
    SupportContact: [SUPPORT_CONTACT_QUERY_KEY],
  },
  reconnectKeys: [
    SUBSCRIPTION_QUERY_KEY,
    TERMS_QUERY_KEY,
    SUPPORT_CONTACT_QUERY_KEY,
  ],
};

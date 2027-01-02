import type { HelpAudienceTab } from "@onepunch/ui/help/help-article.model";

// The Help Center engine (search, tabs, role filtering) is shared by every One Punch app; Water Works adds its own tabs and guides.
export * from "@onepunch/ui/help/help-registry";

/** Water Works' Help Center tabs, in order. */
export const HELP_AUDIENCES: HelpAudienceTab[] = [
  { key: "start", label: "Getting Started" },
  { key: "setup", label: "Owner & Admin" },
  { key: "billing", label: "Billing & Readings" },
  { key: "cashier", label: "Cashier" },
  { key: "maintenance", label: "Repairs" },
  { key: "approver", label: "Approvers" },
];

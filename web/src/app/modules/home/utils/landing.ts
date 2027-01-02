/** Where people start, best first. A cashier can open the dashboard too, but the counter is their work. */
const PREFERRED = ["/dashboard", "/cashiering/counter", "/readings/entry", "/billing/cycle", "/approvals/inbox", "/my-jobs"];

/**
 * The page a person starts on: the migration while it is still going on, the counter for a cashier, otherwise
 * the first of the usual pages they may open. Undefined when they may open none.
 */
export function landingPath(visible: string[], options: { migrating: boolean; cashier: boolean }): string | undefined {
  if (options.migrating && visible.includes("/migration")) return "/migration";
  const pages = visible.filter((path) => path !== "/migration");
  if (options.cashier && pages.includes("/cashiering/counter")) return "/cashiering/counter";
  return PREFERRED.find((path) => pages.includes(path)) ?? pages[0];
}

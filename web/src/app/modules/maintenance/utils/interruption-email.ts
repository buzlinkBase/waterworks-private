import type { InterruptionReach } from "../models/maintenance.model";

const count = (n: number, one: string, many: string) => `${n.toLocaleString()} ${n === 1 ? one : many}`;

/** What ticking the email box does, said before it is saved. */
export function emailNote(reach: InterruptionReach | undefined, { zones, over, before }: { zones: number; over: boolean; before: boolean }): string {
  if (over) return "It is already over, so nobody is emailed.";
  if (zones === 0) return "Choose the zones to see how many have an email.";
  if (!reach) return "";
  if (!reach.canSend) return "Email is not set up on this server. Print the notice instead.";
  const parts = [`${reach.reached.toLocaleString()} of ${count(reach.consumers, "active consumer", "active consumers")} will get it`];
  if (reach.addresses < reach.reached) parts.push(`${count(reach.addresses, "email", "emails")}, as some share an address`);
  if (reach.optedOut > 0) parts.push(`${reach.optedOut.toLocaleString()} set to get none`);
  return `${parts.join(" · ")}. ${before ? "They are emailed again only if the times or zones change, when the water is back, or if it is cancelled." : "They are also told if it moves, when the water is back, and if it is cancelled."}`;
}

import { formatDate, formatMoney, formatReading } from "@/shared/utils/format";
import type { DisconnectionReason, Order, VisitResult } from "../models/disconnection.model";

export const REASON_LABEL: Record<DisconnectionReason, string> = {
  UnpaidBills: "Unpaid bills", ConsumerRequest: "Consumer's request", Violation: "Violation", AlreadyDisconnected: "Disconnected before Water Works",
};
export const VISIT_LABEL: Record<VisitResult, string> = { NobodyHome: "Nobody home", NoAccess: "No access to the meter", Paid: "Consumer paid", Other: "Other" };

export interface OrderStep { key: string; title: string; status: "finish" | "process" | "wait" | "error"; lines: string[] }

/** The order as steps: what was done, by whom and when, and what comes next. */
export function orderSteps(o: Order, currency: string): OrderStep[] {
  const ended = o.status === "Rejected" || o.status === "Cancelled";
  const at = ["Pending", "Approved", "Disconnected", "Reconnecting", "Reconnected"].indexOf(o.status);
  const lines = (...all: (string | null | false | undefined)[]) => all.filter((l): l is string => !!l);
  const steps: OrderStep[] = [];

  if (o.reasonKind !== "AlreadyDisconnected") {
    steps.push({
      key: "made", title: "Work order made", status: "finish",
      lines: lines(`${formatDate(o.requestedAt)} by ${o.requestedBy}`, o.reason + (o.amountDue > 0 ? `: ${formatMoney(o.amountDue, currency)} overdue` : ""),
        o.appliedBy && `Applied for by ${o.appliedBy}`, o.wantedOn && `To be cut on or after ${formatDate(o.wantedOn)}`, o.notes),
    });
    if (ended) {
      steps.push({ key: "ended", title: o.status, status: "error", lines: lines(o.decidedBy && `${formatDate(o.decidedAt)} by ${o.decidedBy}`, o.decisionReason) });
      return steps;
    }
    steps.push({ key: "approved", title: at > 0 ? "Approved" : "Approval", status: at > 0 ? "finish" : "process", lines: at > 0 ? lines(o.decidedBy && `${formatDate(o.decidedAt)} by ${o.decidedBy}`) : ["Waiting for someone to approve it"] });
    steps.push({
      key: "cut", title: at > 1 ? "Service disconnected" : "Disconnect the service", status: at > 1 ? "finish" : at === 1 ? "process" : "wait",
      lines: lines(
        ...o.visits.map((v) => `Visit on ${formatDate(v.on)}: ${VISIT_LABEL[v.result]}${v.note ? `, ${v.note}` : ""} (${v.recordedBy})`),
        at === 1 && (o.overdueNow === 0 ? "What was overdue is paid. Cancel the order; the service stays on." : "Waiting for the crew"),
        at > 1 && `${formatDate(o.disconnectedOn)} by ${o.disconnectedBy ?? "—"}`,
        o.finalReading !== null && `Reading at the cut: ${formatReading(o.finalReading)}`,
        o.unreadableReason && `Meter not read: ${o.unreadableReason}. The usage goes on the first bill after reconnection.`,
        o.finalCharge > 0 && `Last usage: ${formatReading(o.finalUsage)} m³, ${formatMoney(o.finalCharge, currency)}`,
        o.finalChargeDetail,
      ),
    });
  }

  const paid = at === 4 || (at === 3 && o.balance <= 0);
  steps.push({
    key: "asked", title: at >= 3 ? "Reconnection requested" : "Request reconnection", status: at >= 3 ? "finish" : at === 2 ? "process" : "wait",
    lines: at >= 3 ? lines(o.reconnectionRequestedBy && `${o.reconnectionRequestedAt ? `${formatDate(o.reconnectionRequestedAt)} ` : ""}by ${o.reconnectionRequestedBy}`, o.reconnectionFee > 0 && `Reconnection fee: ${formatMoney(o.reconnectionFee, currency)}`)
      : at === 2 ? ["When the consumer asks to be reconnected"] : [],
  });
  steps.push({ key: "paid", title: paid ? "Everything paid" : "Pay everything owed", status: paid ? "finish" : at === 3 ? "process" : "wait", lines: at === 2 || at === 3 ? lines(o.balance > 0 && `Still owes ${formatMoney(o.balance, currency)}`) : [] });
  steps.push({ key: "back", title: at === 4 ? "Service restored" : "Restore the service", status: at === 4 ? "finish" : at === 3 && paid ? "process" : "wait", lines: at === 4 ? [`${formatDate(o.reconnectedOn)} by ${o.reconnectedBy ?? "—"}`] : at === 3 && paid ? ["Waiting for the crew"] : [] });
  return steps;
}

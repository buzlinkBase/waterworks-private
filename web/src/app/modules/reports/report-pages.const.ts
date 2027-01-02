export interface ReportPage {
  /** The report's key in the API, and the last part of its address. */
  key: string;
  label: string;
  /** A smaller heading inside its section, for a section with many reports. */
  heading?: string;
}

export interface ReportSection {
  label: string;
  reports: ReportPage[];
}

/** Every report, under the section the All reports page shows it in. Same keys, groups and order as the API's catalog (ReportService.Catalog): add a report in both. */
export const REPORT_SECTIONS: ReportSection[] = [
  {
    label: "Readings",
    reports: [
      { key: "reading-progress", label: "Reading progress" },
      { key: "unread-meters", label: "Unread meters" },
      { key: "top-consumption", label: "Highest water use" },
      { key: "high-use", label: "High use and possible leaks" },
      { key: "zero-consumption", label: "Zero consumption" },
    ],
  },
  {
    label: "Water",
    reports: [
      { key: "water-balance", label: "Water balance" },
      { key: "regulator-figures", label: "Figures for regulators" },
    ],
  },
  {
    label: "Billing",
    reports: [
      { key: "proof-list", label: "Proof list" },
      { key: "bill-summary", label: "Bill summary" },
      { key: "revenue-by-class", label: "Revenue by classification" },
      { key: "surcharges", label: "Surcharges and add-ons" },
      { key: "discounts", label: "Discounts granted" },
      { key: "early-payments", label: "Early payment incentives" },
      { key: "adjustments", label: "Credit and debit memos" },
    ],
  },
  {
    label: "Collections",
    reports: [
      { key: "collections", label: "Collections" },
      { key: "collections-by-cashier", label: "Collections by cashier" },
      { key: "daily-cash", label: "Daily cash" },
      { key: "payments", label: "Payment register" },
      { key: "advance-payments", label: "Advance payments" },
    ],
  },
  {
    label: "Receivables",
    reports: [
      { key: "receivable-summary", label: "Receivable summary" },
      { key: "ending-balances", label: "Ending balances" },
      { key: "delinquent", label: "Delinquent consumers" },
    ],
  },
  {
    label: "Consumers",
    reports: [
      { key: "consumer-list", label: "Consumer list" },
      { key: "consumer-ledger", label: "Consumer ledger" },
      { key: "ledger", label: "Ledger" },
      { key: "disconnected", label: "Disconnected consumers" },
    ],
  },
  {
    label: "Maintenance",
    reports: [
      { key: "job-register", heading: "Jobs and requests", label: "Job order register" },
      { key: "open-jobs", heading: "Jobs and requests", label: "Open jobs" },
      { key: "job-backlog", heading: "Jobs and requests", label: "Backlog by age" },
      { key: "request-register", heading: "Jobs and requests", label: "Service request register" },
      { key: "deadlines", heading: "On time", label: "Deadlines met" },
      { key: "late-jobs", heading: "On time", label: "Late jobs" },
      { key: "turnaround", heading: "On time", label: "Turnaround time" },
      { key: "jobs-by-type", heading: "What goes wrong", label: "Jobs by problem" },
      { key: "jobs-by-zone", heading: "What goes wrong", label: "Jobs by zone" },
      { key: "causes", heading: "What goes wrong", label: "Causes found" },
      { key: "job-costs", heading: "Costs and people", label: "Job costs" },
      { key: "materials-used", heading: "Costs and people", label: "Materials used" },
      { key: "crew-performance", heading: "Costs and people", label: "Crew and technician performance" },
      { key: "repeat-repairs", heading: "What goes wrong", label: "Repeat repairs" },
      { key: "rework", heading: "What goes wrong", label: "Work sent back" },
      { key: "asset-history", heading: "Assets and water", label: "Asset repair history" },
      { key: "preventive", heading: "Assets and water", label: "Preventive maintenance" },
      { key: "leaks", heading: "Assets and water", label: "Leaks and water lost" },
      { key: "interruptions", heading: "Assets and water", label: "Water interruptions" },
      { key: "repair-charges", heading: "Costs and people", label: "Charged to consumers" },
      { key: "unapproved-emergencies", heading: "Costs and people", label: "Emergencies started without approval" },
    ],
  },
];

/** Reports about one consumer: nobody is there to choose the consumer when a scheduled report is sent. */
export const NOT_SCHEDULED = ["consumer-ledger", "ledger"];

/** The page that lists them all. */
export const REPORTS_PATH = "/reports";

/** The page of the reports that email themselves. */
export const SCHEDULED_PATH = "/reports/scheduled";

export const reportPath = (key: string) => `/reports/${key}`;

/** The sections with the reports whose name, description or section has every word searched for. */
export function searchReports(query: string, describe: (key: string) => string | undefined = () => undefined): ReportSection[] {
  const words = query.toLowerCase().split(/\s+/).filter(Boolean);
  return REPORT_SECTIONS.map((s) => ({
    ...s,
    reports: s.reports.filter((r) => { const text = [s.label, r.heading, r.label, describe(r.key)].join(" ").toLowerCase(); return words.every((w) => text.includes(w)); }),
  })).filter((s) => s.reports.length > 0);
}

export const isMaintenanceReport = (key: string) => REPORT_SECTIONS.some((s) => s.label === "Maintenance" && s.reports.some((r) => r.key === key));

export const findReport = (key: string | undefined) => REPORT_SECTIONS.flatMap((s) => s.reports).find((r) => r.key === key);

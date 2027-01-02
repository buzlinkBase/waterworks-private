export interface ReportPage {
  /** The report's key in the API, and the last part of its address. */
  key: string;
  label: string;
}

export interface ReportSection {
  label: string;
  reports: ReportPage[];
}

/** Every report, under the heading the menu shows it in. Same keys, groups and order as the API's catalog (ReportService.Catalog): add a report in both. */
export const REPORT_SECTIONS: ReportSection[] = [
  {
    label: "Readings",
    reports: [
      { key: "reading-progress", label: "Reading progress" },
      { key: "unread-meters", label: "Unread meters" },
      { key: "top-consumption", label: "Highest water use" },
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
      { key: "job-register", label: "Job order register" },
      { key: "open-jobs", label: "Open jobs" },
      { key: "job-backlog", label: "Backlog by age" },
      { key: "request-register", label: "Service request register" },
      { key: "deadlines", label: "Deadlines met" },
      { key: "late-jobs", label: "Late jobs" },
      { key: "turnaround", label: "Turnaround time" },
      { key: "jobs-by-type", label: "Jobs by problem" },
      { key: "jobs-by-zone", label: "Jobs by zone" },
      { key: "causes", label: "Causes found" },
      { key: "job-costs", label: "Job costs" },
      { key: "materials-used", label: "Materials used" },
      { key: "crew-performance", label: "Crew and technician performance" },
      { key: "repeat-repairs", label: "Repeat repairs" },
      { key: "rework", label: "Work sent back" },
      { key: "asset-history", label: "Asset repair history" },
      { key: "preventive", label: "Preventive maintenance" },
      { key: "leaks", label: "Leaks and water lost" },
      { key: "interruptions", label: "Water interruptions" },
      { key: "repair-charges", label: "Charged to consumers" },
      { key: "unapproved-emergencies", label: "Emergencies started without approval" },
    ],
  },
];

/** Reports about one consumer: nobody is there to choose the consumer when a scheduled report is sent. */
export const NOT_SCHEDULED = ["consumer-ledger", "ledger"];

/** The page of the reports that email themselves. */
export const SCHEDULED_PATH = "/reports/scheduled";

export const reportPath = (key: string) => `/reports/${key}`;

export const isMaintenanceReport = (key: string) => REPORT_SECTIONS.some((s) => s.label === "Maintenance" && s.reports.some((r) => r.key === key));

export const findReport = (key: string | undefined) => REPORT_SECTIONS.flatMap((s) => s.reports).find((r) => r.key === key);

import type { HelpArticle } from "../models/help-article.model";

export const SETUP_ARTICLES: HelpArticle[] = [
  {
    id: "setup-structure",
    title: "Barangays, zones and routes",
    audience: "setup",
    chapter: "1 · Setup",
    summary: "The places your consumers live in, and the routes meter readers walk.",
    purpose: ["Every consumer belongs to a route, a route to a zone, a zone to a barangay. Reading, billing and disconnection dates are set per zone, so the structure decides how the month is run."],
    permission: "waterworks:Structure:View",
    paths: ["/structure"],
    sections: [
      {
        heading: "Set it up",
        steps: [
          { text: "Add each barangay.", link: { label: "Structure", to: "/structure" } },
          { text: "Add the zones of each barangay. A zone is read, billed and cut on its own days." },
          { text: "Add the routes of each zone, in the order a reader walks them." },
        ],
        tips: ["Plan zones around reading days: all consumers read on the same days belong in one zone."],
      },
    ],
    related: ["setup-periods"],
  },
  {
    id: "setup-master-data",
    title: "Classifications and meter brands",
    audience: "setup",
    chapter: "1 · Setup",
    summary: "The lists consumers and meters choose from.",
    purpose: ["Rates, fees and charges can differ by classification (Residential, Commercial, ...). Set the lists before the rates."],
    permission: "waterworks:Master Data:View",
    paths: ["/master-data"],
    sections: [
      {
        heading: "Keep the lists",
        steps: [
          { text: "Check the classifications. Residential, Commercial and Government are there to start; rename or add your own." },
          { text: "Add the meter brands you use." },
        ],
        tips: ["A row that is no longer used is made inactive, never deleted, so old records keep their meaning."],
      },
    ],
    related: ["setup-rates"],
  },
  {
    id: "setup-rates",
    title: "Setting the water rates",
    audience: "setup",
    chapter: "1 · Setup",
    summary: "The tariff: what a consumption costs, per classification.",
    purpose: ["The rate decides the water charge on every bill. A change of tariff is a new rate set from a date, so old bills can always be explained."],
    permission: "waterworks:Rates:View",
    paths: ["/rates"],
    sections: [
      {
        heading: "Add a rate set",
        steps: [
          { text: "Choose how the charge is worked out. Whole usage charges all cubic metres at the rate of the tier the total falls in. Progressive charges block by block: each tier prices only the cubic metres inside it." },
          { text: "Choose who it applies to: the whole location, a barangay, a zone, a route or one consumer. The most specific rate set that has a price list for the consumer wins." },
          { text: "Set the first day, and the last day if it ends." },
          { text: "Add a price list per classification, and optionally per meter size (a list for the exact size wins over one for any size). The first tier usually holds the minimum charge; the last tier has no limit." },
          { text: "Use Try it on the right with a consumption to check the price list before the first bill." },
        ],
        example: {
          title: "Whole usage",
          lines: ["Tiers: up to 10 m³ a fixed 150.00; above that 18.00 a m³.", "A consumption of 21 m³ is above 10, so all 21 m³ cost 21 × 18.00 = 378.00."],
        },
        warning: "Once a bill has used a rate set it is locked. To change prices, add a new rate set that starts on a later date.",
      },
    ],
    related: ["setup-charges", "setup-periods"],
  },
  {
    id: "setup-charges",
    title: "Charges: surcharges, penalties and discounts",
    audience: "setup",
    chapter: "1 · Setup",
    summary: "Everything a bill charges besides the water, named your way and tried before saving.",
    purpose: ["A location decides what extra charges, late-payment penalties and discounts its bills carry. All of it is data you can change, not fixed in the system."],
    permission: ["waterworks:Rates:View", "waterworks:Location Settings:View", "waterworks:Discount:View"],
    paths: ["/charges"],
    sections: [
      {
        heading: "Three kinds of charge",
        steps: [
          { text: "Surcharges: add-on charges such as garbage or sewer. A fixed amount, or a percentage of the water charge with an optional minimum and maximum." },
          { text: "Penalties: late-payment charges on an overdue earlier bill. You can have several, each with its own name, percentage or fixed amount, grace days, how often it repeats, cap, dates and classification." },
          { text: "Discount types: senior citizen, PWD, solo parent, lifeline, or your own. Percent or fixed, a consumption limit, the documents needed, how long an approval lasts, and whether it combines with other discounts." },
        ],
      },
      {
        heading: "Adding one",
        steps: [
          { text: "Press New. Start from a preset if one fits; it only fills the form." },
          { text: "Name it, set the amount, then choose when it is in force and who pays it. The bill text can use tokens such as {name}, {bill} and {basis}." },
          { text: "On the last step, Try a bill shows the real bill lines and total with your draft included. Pick a classification, a consumption and, for penalties, the unpaid amount." },
        ],
        tips: [
          "Turn a charge off instead of deleting it. Clone one to make a variation.",
          "Discounts come off in the order you set. A discount that does not combine is given only when the consumer has no other discount.",
          "Penalties are never discounted.",
        ],
      },
      {
        heading: "Presets and your words",
        body: ["The Presets tab is your own list of starting points. Change, remove or add your own, or keep any charge as a preset from its More menu. The amounts in the starters are examples: check them against the law or ordinance that applies to you. Your words renames the three categories (for example Penalty to Late fee)."],
      },
      {
        heading: "When it takes effect",
        body: ["A charge applies to bills made after it is saved. Make the month's bills again to include it in drafts. Posted bills never change."],
      },
    ],
    related: ["discount-enrollments", "bill-cycle"],
  },
  {
    id: "setup-periods",
    title: "Billing periods and each zone's calendar",
    audience: "setup",
    chapter: "1 · Setup",
    summary: "One period a month, with its own dates for every zone.",
    permission: "waterworks:Billing Schedule:View",
    paths: ["/periods"],
    purpose: ["Zones are read on different days, so every zone has its own calendar inside the month's period: reading, bill date, due date, penalty date and disconnection date. Penalties and disconnection follow these dates."],
    sections: [
      {
        heading: "Plan the month",
        steps: [
          { text: "Add the period for the month.", link: { label: "Billing periods", to: "/periods" } },
          { text: "Open it and set each zone's dates, and who reads it." },
        ],
        tips: ["A period is locked once its bills are posted. Reopening a locked month needs a reason, which is kept on the record."],
      },
    ],
    related: ["readings"],
  },
  {
    id: "setup-bill-layout",
    title: "What a bill says: header and footer",
    audience: "setup",
    chapter: "1 · Setup",
    summary: "The lines a bill carries besides its figures.",
    permission: "waterworks:Location Settings:View",
    paths: ["/billing/layout"],
    sections: [
      {
        heading: "Set the lines",
        steps: [
          { text: "Write the header (under the location's name), the notice (under the customer's details) and the footer of the statement.", link: { label: "Bill layout", to: "/billing/layout" } },
          { text: "The location's name, address and tax numbers come from your company details in the Admin app and are never copied here." },
        ],
      },
    ],
  },
  {
    id: "setup-import",
    title: "Importing your consumers",
    audience: "setup",
    chapter: "1 · Setup",
    summary: "Load consumers, their meters and opening balances from a spreadsheet.",
    permission: "waterworks:Data Import:Run",
    paths: ["/import"],
    sections: [
      {
        heading: "Load them",
        steps: [
          { text: "Open Import and choose your spreadsheet.", link: { label: "Import", to: "/import" } },
          { text: "Review what it found. Nothing is saved until you load it, and problems are listed row by row." },
          { text: "Load it. Opening balances become the first line of each consumer's ledger." },
        ],
        warning: "Set up the structure, classifications and rates first. The import needs the barangays, zones and routes to exist.",
      },
    ],
  },
  {
    id: "setup-approval-workflows",
    title: "Approval workflows",
    audience: "setup",
    chapter: "1 · Setup",
    summary: "Who approves what, step by step.",
    purpose: ["Without a workflow, one person with the approve permission decides a request. A workflow adds steps, named approvers, reminders and escalation for credit and debit memos, discounts, new connections and disconnections."],
    permission: "waterworks:Location Settings:View",
    paths: ["/approvals/workflows"],
    sections: [
      {
        heading: "Make a workflow",
        steps: [
          { text: "Press New workflow (it opens on its own page) and choose what it is for. For memos and connections you can set the amount it applies from; the highest matching workflow wins." },
          { text: "Add steps. Each step names its approvers (a permission, roles or people) and how many approvals it needs." },
          { text: "Fold or open steps, and reorder them with the arrows. A request goes through the steps in order." },
          { text: "Optionally set reminders and an escalation person under Reminders and escalation." },
        ],
        tips: [
          "Owner and Admin override lets an Owner or Admin decide any step. Turn it on or off in Settings at the top of the page.",
          "A workflow with requests waiting cannot be edited. Switch it off and add a new one.",
        ],
      },
    ],
    related: ["approve-requests"],
  },
];

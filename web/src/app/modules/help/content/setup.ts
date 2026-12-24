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
        heading: "Three kinds of charge, and E-VAT",
        steps: [
          { text: "Surcharges: add-on charges such as garbage or sewer. A fixed amount, or a percentage of the water charge with an optional minimum and maximum." },
          { text: "Penalties: late-payment charges on an overdue earlier bill. You can have several, each with its own name, percentage or fixed amount, grace days, how often it repeats, cap, dates and classification." },
          { text: "Discount types: senior citizen, PWD, solo parent, lifeline, or your own. Percent or fixed, a consumption limit, the documents needed, how long an approval lasts, and whether it combines with other discounts." },
        ],
      },
      {
        heading: "E-VAT",
        body: ["Every location starts with E-VAT, 12% of the water charge after discounts, on the bill of every consumer. Seniors and PWD pay it too, on their discounted charge.", "Change the rate, or turn it off if the location is VAT exempt, on the E-VAT tab. To leave one consumer out, edit that consumer and set VAT to Exempt: the bill then shows E-VAT (exempt) at 0.00."],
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
          "Discounts come off in the order you set. A discount that does not combine, such as senior or PWD, is never added to another: the consumer gets whichever makes the lowest bill.",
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
    title: "Importing from Excel and moving in",
    audience: "setup",
    chapter: "1 · Setup",
    summary: "Load your places, lists, meters, charges and consumers from Excel files, with their last readings and unpaid balances.",
    purpose: ["Every import works the same way: download the template, fill it in, check it, fix what is wrong, load it. Nothing is saved until you load."],
    paths: ["/import", "/migration"],
    sections: [
      {
        heading: "Any import",
        steps: [
          { text: "Open the page of what you want to load (Structure, Master data, Meters, Charges or Consumers) and press Import." },
          { text: "Download the template. Its dropdowns hold your own setup." },
          { text: "Choose the filled-in file and press Check the file." },
          { text: "Correct the rows with problems on the screen and press Check again, or download only those rows, fix them in Excel and choose that file." },
          { text: "Load it. You can also load only the rows without problems and come back to the rest." },
        ],
        tips: [
          "Lists skip what is already there, so a longer version of the same file can be loaded again.",
          "Rates are different: the file fills in the New rate set form, and you save it yourself.",
        ],
      },
      {
        heading: "Consumers, in three files",
        steps: [
          { text: "Consumer details adds the consumers. Choose the barangay first in the file, then the zone and route.", link: { label: "Consumer details", to: "/import/consumers" } },
          { text: "Meters and last readings already lists everyone still without a meter. The last reading is where their first reading here starts from.", link: { label: "Meters and last readings", to: "/import/consumer-meters" } },
          { text: "Unpaid balances lists everyone without a balance yet. Leave the row blank for those who owe nothing.", link: { label: "Unpaid balances", to: "/import/consumer-balances" } },
          { text: "For one consumer at a time, use New consumer and fill in Beginning entry.", link: { label: "New consumer", to: "/consumers/new" } },
        ],
        tips: [
          "Enter one total balance per consumer, with penalties already included: none are added to it. A negative amount is an advance.",
          "An opening balance is entered once. Correct it with a debit or credit memo.",
          "A file that already has everything on one sheet loads through Consumer details.",
        ],
      },
      {
        heading: "The Migration page",
        body: ["Migration lists the steps in order and what is still missing. It stays at the top of the menu until the owner or a location manager declares the migration complete."],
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

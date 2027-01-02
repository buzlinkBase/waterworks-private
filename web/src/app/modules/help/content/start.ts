import type { HelpArticle } from "../models/help-article.model";

export const START_ARTICLES: HelpArticle[] = [
  {
    id: "welcome",
    title: "Welcome to Water Works",
    audience: "start",
    chapter: "Start here",
    summary: "What the system covers, the order to do things in, and which guides to read for your role.",
    purpose: [
      "Water Works runs a water utility's billing: consumers and meters, monthly readings, bills, charges and discounts, payments at the cashier, and follow-up on unpaid accounts. Each location (your company) has its own data.",
    ],
    paths: ["/home"],
    sections: [
      {
        heading: "Which guides to read",
        steps: [
          { text: "Owner or Admin setting up a location: Owner & Admin, starting with the setup guides in order." },
          { text: "Billing staff and meter readers: Billing & Readings, starting with the monthly cycle." },
          { text: "Cashiers: Cashier, to receive payments and close your drawer." },
          { text: "Anyone who approves requests: Approvers." },
        ],
        tips: ["The menu and this Help Center only show what your role can use."],
      },
      {
        heading: "How the menu is ordered",
        body: ["The side menu follows the monthly work: Consumers, Readings, Billing, Payments, Follow-up, Reports. Setup is at the bottom, but do it first. While you are moving in, Migration at the top lists what is left to do, and each setup page ends with a Next step link."],
      },
      {
        heading: "Getting around quickly",
        steps: [
          { text: "Press Ctrl+K (or Cmd+K) or click Search in the header to jump to any page, or to a consumer by name or account number." },
          { text: "Click the star in the header to pin the page you are on. Pinned pages stay at the top of the menu (up to 8)." },
          { text: "The bell in the header shows requests waiting for your approval, decisions on yours, jobs given to you and water interruptions. Click one to open its page." },
          { text: "Click the ? icon to open the guide for the screen you are on." },
        ],
      },
    ],
    related: ["monthly-cycle", "faq"],
  },
  {
    id: "monthly-cycle",
    title: "The monthly cycle at a glance",
    audience: "start",
    chapter: "Start here",
    summary: "From opening a billing period to the money in the drawer: the steps every month follows.",
    purpose: ["Every month follows the same road. Knowing it makes every screen easier to place."],
    sections: [
      {
        heading: "Each month, in order",
        steps: [
          { text: "Add the billing period and set each zone's dates: reading, bill, due, penalty and disconnection.", link: { label: "Billing periods", to: "/periods" } },
          { text: "Read the meters and enter the readings, route by route.", link: { label: "Reading entry", to: "/readings/entry" } },
          { text: "Review the readings. Approve the good ones; warnings (no use, high use) deserve a second look.", link: { label: "Review readings", to: "/readings/review" } },
          { text: "Make the bills for a zone, check the proof list of exceptions, then post them.", link: { label: "Billing cycle", to: "/billing/cycle" } },
          { text: "Release and print the bills. Consumers pay at the cashier, oldest bill first.", link: { label: "Cashier counter", to: "/cashiering/counter" } },
          { text: "After the penalty and disconnection dates, follow up on what is still unpaid.", link: { label: "Aging", to: "/aging" } },
        ],
        tips: ["A posted bill is final. A correction is a credit or debit memo (Adjustments), never an edit. If a whole month was billed wrong, remove its bill run and bill it again."],
      },
    ],
    related: ["bill-cycle", "readings", "cashiering"],
  },
  {
    id: "faq",
    title: "Common questions",
    audience: "start",
    chapter: "Start here",
    summary: "Short answers to what people ask most.",
    sections: [
      {
        heading: "Why can't I edit a rate set?",
        body: ["Once a bill has used a rate set it is locked, so an old bill can always be explained. Add a new rate set that takes effect from a date instead."],
      },
      {
        heading: "My new charge isn't on the bills",
        body: ["A charge, penalty or discount applies to bills made after it is saved. Make the month's bills again to include it in drafts. Posted bills never change."],
      },
      {
        heading: "Why does \"Try a bill\" say no rate has a price list?",
        body: ["The try-out uses a location-wide rate set with a price list for the classification you picked (and a meter size, if your lists are per size). Add or adjust the rate first."],
      },
      {
        heading: "A bill says it is out of date when I post it",
        body: ["A reading or rate changed after the bills were made, or a payment that earned an early payment incentive on them was reversed. Generate the bills again, check the proof list, then post."],
      },
      {
        heading: "Where did the old Penalties and Surcharges pages go?",
        body: ["They are sections of Charges, under Setup. The old addresses still lead there."],
      },
    ],
  },
];

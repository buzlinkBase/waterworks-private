import type { HelpArticle } from "../models/help-article.model";

export const BILLING_ARTICLES: HelpArticle[] = [
  {
    id: "consumers",
    title: "Consumers and meters",
    audience: "billing",
    chapter: "Consumers",
    summary: "Find a consumer, see their meter and ledger, and change their details.",
    permission: "waterworks:Consumer:View",
    paths: ["/consumers", "/meters"],
    sections: [
      {
        heading: "Working with consumers",
        steps: [
          { text: "Search by name or account number, or filter by barangay, zone and route.", link: { label: "Consumers", to: "/consumers" } },
          { text: "Open a consumer to see the meter history, the ledger and their balance." },
          { text: "A meter is put on a consumer from the consumer's page. The Meters page shows the stock and where each meter is.", link: { label: "Meters", to: "/meters" } },
        ],
        tips: [
          "A consumer can be exempted from penalties, or billed a flat rate instead of by reading, on their own page.",
          "Press Ctrl+K and type a name or account number to jump straight to a consumer.",
        ],
      },
    ],
  },
  {
    id: "new-connections",
    title: "New connections and the fee schedule",
    audience: "billing",
    chapter: "Consumers",
    summary: "From an application to an active account, and the fees new connections pay.",
    purpose: ["A new connection is applied for, inspected, approved, paid for, installed and activated. Approval creates the account and charges the fees; the consumer pays them at the cashier."],
    permission: "waterworks:Service Application:View",
    paths: ["/applications"],
    sections: [
      {
        heading: "The fee schedule",
        body: ["The Fee schedule tab lists what new connections pay: the connection fee, the meter, a deposit. Each fee has a name, an amount, and optionally a classification it is limited to."],
        steps: [
          { text: "Name is what appears on the application and the consumer's bill." },
          { text: "Code is only a short unique reference for the fee. It fills in from the name; change it if you like." },
          { text: "Mark a fee as a deposit when it is held for the consumer rather than kept as income." },
          { text: "Turn a fee off to stop charging it to new applications without losing it." },
        ],
      },
      {
        heading: "An application",
        steps: [
          { text: "Press New application. Enter the applicant's name, the address of the connection, contact details, the classification, the meter size and the route where it will be read." },
          { text: "Inspect it, then approve it (this may go through an approval workflow). The account is created and the fees are charged. An application can also be rejected or cancelled." },
          { text: "The consumer pays the fees at the cashier. Then use Install meter, and Activate." },
        ],
      },
    ],
    related: ["cashiering"],
  },
  {
    id: "discount-enrollments",
    title: "Discount enrollments: senior citizen, PWD and others",
    audience: "billing",
    chapter: "Consumers",
    summary: "Enrol a consumer in a discount, record the ID, and keep it renewed.",
    purpose: ["Billing gives a discount only while the consumer's enrollment is approved and in date. The discount types (rate, limits, documents) are set up under Charges."],
    permission: "waterworks:Discount:View",
    paths: ["/discounts"],
    sections: [
      {
        heading: "Enrol a consumer",
        steps: [
          { text: "Press New application. Choose the consumer and the discount." },
          { text: "Enter the ID number from the Senior citizen or PWD ID. Some discounts require it. One ID can back only one active enrollment of a discount." },
          { text: "If the discount is for another person in the household, write their name under Discount is for." },
          { text: "Tick the documents shown. All required documents must be on file before approval." },
          { text: "Approve it (a manager, or the approval workflow). Set when it starts and its renewal date, or leave them to the discount's default validity." },
        ],
        tips: [
          "Use ID details to correct the ID number or the name while the enrollment is still pending.",
          "Enrollments ending within 30 days are flagged on the bill so staff can renew them. Renewing may ask for the documents again.",
        ],
      },
    ],
    related: ["setup-charges"],
  },
  {
    id: "readings",
    title: "Entering and reviewing readings",
    audience: "billing",
    chapter: "Readings",
    summary: "Type each meter's reading route by route, then check it before billing.",
    permission: ["waterworks:Reading:Capture", "waterworks:Reading:View"],
    paths: ["/readings"],
    sections: [
      {
        heading: "Reading entry",
        steps: [
          { text: "Pick the period and a route.", link: { label: "Reading entry", to: "/readings/entry" } },
          { text: "Type each meter's current reading and press Enter: it saves and moves to the next meter. Warnings show as you type." },
        ],
      },
      {
        heading: "Review before billing",
        steps: [
          { text: "Open Review readings.", link: { label: "Review readings", to: "/readings/review" } },
          { text: "Readings with a warning (no use, unusually high use) are worth a second look." },
          { text: "Approve the good ones; reject any that need to be read again. Only approved readings are billed." },
        ],
      },
    ],
    related: ["bill-cycle"],
  },
  {
    id: "bill-cycle",
    title: "Making, posting and releasing the bills",
    audience: "billing",
    chapter: "Billing",
    summary: "Start the bills for a zone, check the proof list, post and release.",
    purpose: ["A bill is made from the approved reading, the rate and the charges in force on the bill date, plus what the consumer already owed."],
    permission: "waterworks:Bill Run:View",
    paths: ["/billing/cycle", "/billing/runs"],
    sections: [
      {
        heading: "Make the bills",
        steps: [
          { text: "Open the Billing cycle. Each zone shows whether it is scheduled, read, reviewed and billed.", link: { label: "Billing cycle", to: "/billing/cycle" } },
          { text: "When a zone's readings are approved, start its bills. Consumers who could not be billed (no reading, no rate, not approved) are listed with the reason as exceptions." },
          { text: "Check the proof list, fix the exceptions, and generate again if needed. Drafts are replaced; posted bills stay." },
          { text: "Post the bills. They become final and enter each consumer's ledger." },
          { text: "Release them to hand out or print." },
        ],
        warning: "If a reading or rate changed after the proof list was made, posting stops and asks you to generate the bills again.",
      },
      {
        heading: "Bill a month again",
        steps: [
          { text: "Open the bill run and press Remove run. Its bills are cancelled in each consumer's ledger, with your reason.", link: { label: "Bill runs", to: "/billing/runs" } },
          { text: "Correct what was wrong. A rate can be edited again; an approved reading is rejected under Review readings, then entered again." },
          { text: "Make the bills again from the Billing cycle. They get new bill numbers; the old numbers are not used again." },
        ],
        tips: ["A bill that was paid, corrected with a memo, disputed or followed by a later bill stays. The screen says which, and what to do first.", "Take back any printed copies of the removed bills."],
      },
      {
        heading: "Remove one bill",
        steps: [
          { text: "Open the bill run and press the bin on the bill's row, or open the bill and press Remove bill. The other bills stay.", link: { label: "Bill runs", to: "/billing/runs" } },
          { text: "Correct what was wrong, then press Make again on the run. Only bills that are missing or still drafts are made." },
        ],
        tips: ["A posted bill asks for a reason and is cancelled in the consumer's ledger. A bill that was paid, corrected, disputed or followed by a later bill can't be removed."],
      },
      {
        heading: "What a bill contains",
        body: ["The water charge, discounts, penalties on overdue earlier bills, surcharges, and the previous balance. Penalties and surcharges are charges of this bill; the previous balance is shown but is not a charge of this bill."],
      },
    ],
    related: ["adjustments", "setup-charges"],
  },
  {
    id: "adjustments",
    title: "Adjustments: credit and debit memos",
    audience: "billing",
    chapter: "Billing",
    summary: "Correct a bill without editing it.",
    purpose: ["A posted bill is never edited. A correction is a numbered credit or debit memo that takes effect once approved."],
    permission: "waterworks:Adjustment:View",
    paths: ["/adjustments"],
    sections: [
      {
        heading: "Make a correction",
        steps: [
          { text: "Press New and choose the consumer and the kind of memo (credit or debit).", link: { label: "Adjustments", to: "/adjustments" } },
          { text: "Say what it is because of, the amount, optionally the bill it is about, and the reason. It goes for approval (through a workflow if you set one)." },
          { text: "Once approved it appears in the consumer's ledger and changes what they owe." },
        ],
      },
    ],
  },
  {
    id: "disputes",
    title: "Bill disputes",
    audience: "billing",
    chapter: "Billing",
    summary: "When a consumer contests a posted bill.",
    permission: "waterworks:Dispute:View",
    paths: ["/disputes"],
    sections: [
      {
        heading: "Handle a dispute",
        steps: [
          { text: "Open a dispute on the bill and write what is contested.", link: { label: "Bill disputes", to: "/disputes" } },
          { text: "While it is open, the location's rules can hold the bill's penalty and disconnection." },
          { text: "Resolve it, with an adjustment if the bill was wrong, or withdraw it." },
        ],
      },
    ],
    related: ["adjustments"],
  },
  {
    id: "follow-up",
    title: "Aging and disconnection",
    audience: "billing",
    chapter: "Follow-up",
    summary: "See who owes and for how long, and cut and reconnect service.",
    permission: ["waterworks:Ledger:View", "waterworks:Disconnection:View"],
    paths: ["/aging", "/disconnections"],
    sections: [
      {
        heading: "Aging",
        body: ["Unpaid charges by age, oldest first. The age groups are a location setting."],
      },
      {
        heading: "Disconnection",
        steps: [
          { text: "The Overdue list shows who is past a disconnection date with a bill unpaid. A minimum overdue amount can be set under Rules.", link: { label: "Disconnection", to: "/disconnections" } },
          { text: "Create work orders to cut the service, then complete them." },
          { text: "Reconnect once everything owed is paid. A reconnection fee can be set under Rules." },
        ],
        tips: ["An open bill dispute can hold disconnection, if your rules say so."],
      },
    ],
  },
  {
    id: "reports",
    title: "Reports",
    audience: "billing",
    chapter: "Follow-up",
    summary: "Day-to-day numbers for the month.",
    permission: "waterworks:Water Reports:View",
    paths: ["/reports"],
    sections: [
      {
        heading: "Find a report",
        steps: [{ text: "Open Reports and pick one: readings, bills, collections, memos or disconnections for the month.", link: { label: "Reports", to: "/reports" } }],
      },
    ],
  },
];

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
          { text: "A meter taken off a consumer in working condition is back in stock at once, ready for the next consumer. A faulty one is kept aside until you mark it good." },
        ],
        tips: [
          "A consumer can be exempted from penalties, or billed a flat rate instead of by reading, on their own page.",
          "The name, address, phone and email are also on the Admin app's Consumers list. Change them in either place. Your other One Punch apps don't receive consumers.",
          "Press Ctrl+K and type a name or account number to jump straight to a consumer.",
        ],
      },
    ],
  },
  {
    id: "new-connections",
    title: "New connections",
    audience: "billing",
    chapter: "Consumers",
    summary: "From an application to an active account, and the fees new connections pay.",
    purpose: ["A new connection is applied for, inspected, approved, paid for, installed and activated. Approval creates the account and charges the fees. The meter can be installed only after the fees are paid, or waived with approval."],
    permission: "waterworks:Service Application:View",
    paths: ["/applications"],
    sections: [
      {
        heading: "An application",
        steps: [
          { text: "Press New application. Enter the applicant's name, the address of the connection, contact details, the classification, the meter size and the route where it will be read." },
          { text: "Inspect it, then approve it (this may go through an approval workflow). The account is created and the fees are charged. An application can also be rejected or cancelled." },
          { text: "The consumer pays the fees at the cashier. Install meter appears only after that.", link: { label: "Cashier counter", to: "/cashiering/counter" } },
          { text: "Use Install meter: pick a meter in stock and enter its reading. Then use Activate." },
        ],
      },
      {
        heading: "Waiving fees for a consumer with an exception",
        steps: [
          { text: "On the approved application, use Waive fees. Tick the fees to waive and say why." },
          { text: "The waiver goes for approval as a credit memo (Connection fee waiver), through the credit and debit memo workflow. Someone other than you approves it.", link: { label: "Adjustments", to: "/adjustments" } },
          { text: "Once it is approved, the waived fees are closed and Install meter appears. Fees you did not waive are still paid at the cashier." },
        ],
        tips: [
          "One waiver waits at a time. To change it, cancel it under Adjustments and ask again.",
          "A waiver covers only what is still owed. If the consumer pays while it waits, it can't be approved: reject it and ask again.",
        ],
      },
    ],
    related: ["cashiering", "adjustments"],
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
          { text: "Press New application. Choose the consumer and the discount. A consumer not registered yet is added with Add new consumer at the top of the list: save it in the new tab, then come back and pick it." },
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
          { text: "Press Record a dispute, find the bill by its number, the account number or the consumer's name, choose it and write what is contested.", link: { label: "Bill disputes", to: "/disputes" } },
          { text: "While it is open, the bill's penalty and disconnection can be held. Choose which in Settings, under Setup." },
          { text: "Resolve it, with an adjustment if the bill was wrong, or withdraw it." },
        ],
      },
    ],
    related: ["adjustments"],
  },
  {
    id: "deposits",
    title: "Deposits",
    audience: "cashier",
    chapter: "Payments",
    summary: "Whose deposit you hold, and how much in all.",
    purpose: ["A deposit is the consumer's money, held until the account is closed. It is not income."],
    permission: "waterworks:Ledger:View",
    paths: ["/deposits"],
    sections: [
      {
        heading: "Read the list",
        steps: [
          { text: "Held: paid, and still with you. Not paid: charged with the connection but still owed, all or part. A part payment counts for the connection fees first.", link: { label: "Deposits", to: "/deposits" } },
          { text: "Returned: the account was closed. The list shows what went to unpaid bills and what was given back." },
          { text: "Waived: approved as an exception, so nothing was paid and nothing is given back." },
        ],
        tips: ["Which fees are deposits is set in Master data, under Fee types; the amounts are in Charges, Connection fees.", "Deposits taken before you used Water Works come in from a file: Import, on this page. One loaded by mistake can be removed there, until the account is closed."],
      },
    ],
    related: ["new-connections"],
  },
  {
    id: "follow-up",
    title: "Aging",
    audience: "billing",
    chapter: "Follow-up",
    summary: "See who owes and for how long.",
    permission: "waterworks:Ledger:View",
    paths: ["/aging"],
    sections: [
      {
        heading: "Aging",
        body: ["Unpaid charges by age, oldest first. Change the age groups in Settings, under Setup."],
      },
    ],
    related: ["disconnection"],
  },
  {
    id: "disconnection",
    title: "Disconnection and reconnection",
    audience: "billing",
    chapter: "Follow-up",
    summary: "From the notice to the cut, and back on again.",
    permission: "waterworks:Disconnection:View",
    paths: ["/disconnections", "/disconnections/due"],
    sections: [
      {
        heading: "Disconnect for unpaid bills",
        steps: [
          { text: "Open For disconnection. Under Notices, choose the consumers and print their notices. Each says what is unpaid and the first day service may be cut.", link: { label: "For disconnection", to: "/disconnections/due" } },
          { text: "Once the notice period has passed they are listed under Can be cut now. Search or choose a route, export the list to Excel if you need it, then choose them and make work orders." },
          { text: "Someone else approves the orders." },
          { text: "Under Disconnection orders, print the crew sheet. It lists the approved orders by route and marks anyone who has paid since.", link: { label: "Disconnection orders", to: "/disconnections" } },
          { text: "After the visit, mark the order disconnected with the meter reading, or record why it was not cut. An order that was not cut stays open." },
        ],
        tips: ["Paid before the cut? Cancel the order. The service stays on.", "An open bill dispute can hold disconnection, if your rules say so.", "The notice period, no-cut days, smallest amount and reconnection fee are in Settings, under Setup."],
      },
      {
        heading: "Disconnect for another reason",
        body: ["Open the consumer's page. In the Service card press Disconnect and choose the consumer's request or a violation. It needs approval too, but no overdue bill or notice."],
      },
      {
        heading: "The last usage",
        body: [
          "Water used since the last bill is charged when the service is cut, at the consumer's normal rate with the minimum charge, their discount and VAT. You see the amount before you confirm.",
          "A reading that was not billed yet is included, so nothing is charged twice. After reconnection, the next bill starts from the reading at the cut.",
          "If the meter can't be read, say why. The usage then goes on the first bill after reconnection.",
        ],
      },
      {
        heading: "Reconnect",
        steps: [
          { text: "When the consumer asks, press Request reconnection on the order or on the consumer's page. The reconnection fee is charged." },
          { text: "They pay everything owed at the counter or through a payment app." },
          { text: "The crew restores the service and the order is marked reconnected. Billing starts again." },
        ],
        tips: ["Requested by mistake? Undo the request: the fee is cancelled, unless it was already paid.", "A consumer who was already disconnected when you moved to Water Works is reconnected the same way, from their page."],
      },
    ],
    related: ["disputes"],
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

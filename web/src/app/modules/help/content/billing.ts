import type { HelpArticle } from "../models/help-article.model";

export const BILLING_ARTICLES: HelpArticle[] = [
  {
    id: "consumers",
    title: "Consumers and meters",
    audience: "billing",
    chapter: "Consumers",
    summary: "Find a consumer, see their meter and ledger, change their details, and link the accounts of one owner.",
    permission: "waterworks:Consumer:View",
    paths: ["/consumers", "/meters", "/map"],
    sections: [
      {
        heading: "Working with consumers",
        steps: [
          { text: "Search by name, account number, address or meter number, or filter by barangay, zone and route.", link: { label: "Consumers", to: "/consumers" } },
          { text: "Open a consumer to see the meter history and their balance. Press View ledger for every bill, payment and correction, and narrow it by date, type, or a bill or receipt number. Export gives the entries you filtered." },
          { text: "A meter is put on a consumer from the consumer's page. The Meters page shows the stock and where each meter is.", link: { label: "Meters", to: "/meters" } },
          { text: "If the installed date or starting reading was typed wrong, press Correct installation (the pencil) beside the meter. To change the starting reading, reject the month's reading first if it is already approved. After a bill is posted from it, correct the bill with a memo instead." },
          { text: "To remove or replace a meter, press Take off on the consumer's page and enter its reading. The usage since the last bill is charged at once. Then put the new meter on: it starts from its own reading." },
          { text: "A meter taken off a consumer in working condition is back in stock at once, ready for the next consumer. A faulty one is kept aside until you mark it good." },
        ],
        tips: [
          "If a meter can't be read, or a faulty one shows a wrong reading, tick The meter could not be read and say why. The usage is charged up to the last reading on file.",
          "The usage charged when a meter is taken off is priced like a bill, so the minimum charge can apply there and again on the month's bill. If that isn't fair to the consumer, correct it with a credit memo.",
          "Once a meter is taken off, the last bill made from it can't be removed. Correct it with a credit or debit memo.",
          "A consumer can be exempted from penalties, or billed a flat rate instead of by reading, on their own page.",
          "The name, address, phone and email are also on the Admin app's Consumers list. Change them in either place. Your other One Punch apps don't receive consumers.",
          "Press Ctrl+K and type a name or account number to jump straight to a consumer.",
        ],
      },
      {
        heading: "See them on the map",
        steps: [
          { text: "Open the map to see each consumer as a dot in the color of its classification, each route as a line in walking order, and the zones and barangays outlined around their consumers.", link: { label: "Map", to: "/map" } },
          { text: "Choose a barangay, zone or route to look closer, and click a dot to see whose it is." },
          { text: "Consumers with no location are listed under the map. Press Add location, search for the street, barangay or landmark to move the map there, and click where the meter is. Or fill the latitude and longitude columns in the consumer import. To correct one, click its dot and press Move." },
        ],
        tips: ["If a zone stretches far outside its area, one of its consumers probably has a wrong coordinate or the wrong route."],
      },
      {
        heading: "Close an account",
        steps: [
          { text: "Open the consumer, press Close account, and enter the reason and the meter's final reading." },
          { text: "Check the amounts. The usage since the last bill is charged, the deposit pays what is owed, and the rest of it is given back." },
          { text: "If the deposit doesn't cover the last usage, press Take off on the meter first. The charge is then on the account, so the cashier can collect it. Close the account after that." },
        ],
        tips: ["If the meter can't be read, tick that and say why. The usage is charged up to the last reading on file."],
      },
      {
        heading: "One owner, several connections",
        body: ["Each connection is an account of its own, with its own number, meter, rate and bill. Link the accounts to see them together."],
        steps: [
          { text: "Already have both accounts? Open one, press Link an account under Connections and choose the other.", link: { label: "Consumers", to: "/consumers" } },
          { text: "For a connection still to be installed, press Add another connection, then Apply for a new connection. It goes through inspection, approval and fees. The new account is linked when the application is approved." },
          { text: "For a connection already in service, such as one from your old records, choose Register an existing connection instead. The account is active as soon as you save it, with no approval or fees. The name and contact details are copied. Enter the address of that connection." },
        ],
        tips: [
          "Total balance adds up the linked accounts. A payment or advance on one account never pays another.",
          "To tell apart accounts under one name, use the account number, the meter number or the address of the connection.",
          "Unlink takes one account out. Its bills and balance don't change.",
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
          { text: "Press New application. If the applicant already has an account, choose it under Existing consumer: their name and contact details are copied." },
          { text: "Enter the applicant's name, the address of the connection, contact details, the classification, the meter size and the route where it will be read." },
          { text: "Under After which consumer, choose the neighbor the meter reader visits just before this one. Left blank, the new account goes last on the route." },
          { text: "Tick Exempt from VAT only for an applicant who never pays it. It is copied to the account on approval." },
          { text: "Inspect it. The inspector can set or correct After which consumer from what is seen on site, and press Choose on the map to click where the meter goes." },
          { text: "Approve it (this may go through an approval workflow). The account is created and the fees are charged. An application can also be rejected or cancelled." },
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
    related: ["cashiering", "adjustments", "transfers"],
  },
  {
    id: "transfers",
    title: "Moving a connection to another place",
    audience: "billing",
    chapter: "Consumers",
    summary: "Move a consumer's connection to a new address, or elsewhere on the same property.",
    purpose: ["The account stays the same: its number, bills, balance and deposit go along. Only the address, route and, if you change it, the meter are new."],
    permission: "waterworks:Service Application:View",
    paths: ["/transfers"],
    sections: [
      {
        heading: "Move a connection",
        steps: [
          { text: "Press Move a connection, or open the consumer and press it there. Choose the consumer and where it goes, and give the reason.", link: { label: "Transfers", to: "/transfers" } },
          { text: "Tick the documents received. You can add the rest later with Documents." },
          { text: "Inspect the new place, and press Choose on the map to click where the meter goes. Add materials or permits as charges." },
          { text: "Someone else approves it. The fee and the added charges go on the account." },
          { text: "The consumer pays what they owe and the charges.", link: { label: "Cashier counter", to: "/cashiering/counter" } },
          { text: "Once the crew has moved it, use Record the move. The account now has the new address and is read last on its new route." },
        ],
        tips: [
          "Your location may skip the inspection or approval, or ask for less to be paid first. Transfer rules shows what applies.",
          "The new address and route apply only once the move is recorded. A bill already made keeps the old address.",
          "A new owner is not a transfer. Close the old account and take a new connection.",
        ],
      },
      {
        heading: "The meter and the last usage",
        body: ["The same meter moves: the next bill covers the whole month, unless your location charges the old place's usage on the day of the move."],
        steps: [
          { text: "Another meter is fitted: choose Another meter and enter the old one's reading. The usage since the last bill is charged at once, and the new meter starts from its own reading." },
          { text: "The old meter can't be read: tick that, and say why. The usage is charged up to the last reading on file." },
        ],
        tips: ["Usage charged at the move is priced like a bill, so the minimum charge can apply there and again on the month's bill. If that isn't fair to the consumer, correct it with a credit memo."],
      },
      {
        heading: "The consumer still owes",
        steps: [
          { text: "When you take the request, tick Ask to move it with this unpaid and say why. It then always needs approval, and the approver sees the amount and the reason." },
        ],
      },
      {
        heading: "Cancel a transfer",
        body: ["Use Cancel the transfer before the move is recorded. Its charges are taken back. If one is already paid, reverse that payment first."],
      },
    ],
    related: ["consumers", "new-connections", "cashiering", "setup-settings"],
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
          { text: "Under E-VAT, leave As the discount says, or choose for this consumer. The exemption lasts only while the discount is given." },
          { text: "Tick the documents shown. All required documents must be on file before approval." },
          { text: "Approve it (a manager, or the approval workflow). Set when it starts and its renewal date, or leave them to the discount's default validity." },
        ],
        tips: [
          "Use ID and E-VAT details to correct the ID number, the name or the E-VAT choice while the enrollment is still pending.",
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
          { text: "Type each meter's current reading and press Enter: it saves and moves to the next meter. Warnings show as you type. To jump to one consumer on any route, search by account, name or meter number and press Enter." },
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
    id: "water-produced",
    title: "Recording the water produced",
    audience: "billing",
    chapter: "Readings",
    summary: "What went into the network each month, to see how much was not billed.",
    permission: ["waterworks:Reading:Capture", "waterworks:Reading:View"],
    paths: ["/production"],
    sections: [
      {
        heading: "Add your sources once",
        steps: [
          { text: "Under Sources and zone meters, add each well, spring, plant or connection where water enters your network. This needs permission to change master data.", link: { label: "Water produced", to: "/production" } },
          { text: "Add a zone meter if a meter measures the water going into one zone. It is not added to the water produced, because a source already counted it; it shows the loss of that zone." },
        ],
      },
      {
        heading: "Every month",
        steps: [
          { text: "Choose the billing period and enter the two readings of each meter. The previous one is filled in from the last month." },
          { text: "If a meter was replaced, or there is none, enter the volume instead." },
          { text: "Open the Water balance report to compare it with the bills. The water crews estimate was lost in leaks repaired that month is shown beside the loss, and the rest as not explained.", link: { label: "Water balance", to: "/reports/water-balance" } },
        ],
      },
    ],
    related: ["readings", "reports"],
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
        heading: "When a consumer was skipped",
        body: ["Someone left out of a month is caught up on their next bill by itself, unless your location switched this off. The bill lists the earlier months, and the proof list marks it Earlier months."],
        steps: [
          { text: "Best: fix the cause shown under Not billed, then make that month's bills again. If the month is locked, reopen it first." },
          { text: "Or leave it. If the meter was read, the next bill charges that month by its own reading. If it was not read, the next reading holds the water of both months, and it is shared evenly between them." },
        ],
        tips: [
          "Not read in November, and 25 m³ more in December: 12 m³ is charged for November and 13 m³ for December. Priced together, all 25 m³ could fall in a higher rate.",
          "Each month is priced at the rate in force on the new bill's date, and carries its own minimum charge.",
          "Monthly add-ons such as a garbage fee, and fixed discounts, count once on the bill. Add a debit or credit memo if the skipped month needs its own.",
          "A month already on a posted later bill can't be billed again. Remove that bill first if you want them separate.",
          "Choose how it works in Settings, under Unbilled months.",
        ],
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
        body: ["The water charge, discounts, penalties on overdue earlier bills, surcharges, incentives for earlier bills paid early, and the previous balance. Penalties and surcharges are charges of this bill; the previous balance is shown but is not a charge of this bill."],
      },
      {
        heading: "A consumer who paid in advance",
        body: ["The advance is taken off the next bill by itself. It is read again when you post, so a payment received after the drafts were made also counts. Whatever the bill doesn't use waits for the one after."],
        tips: [
          "The statement shows the advance before the bill, the part applied to it and what is left. If the advance covers everything, the total amount due is zero.",
          "In the bill lists, the proof list and the reports, Total due is what is to be paid and Advance left is what stays for the next bills. One consumer's advance never lowers the total the others owe.",
          "A payment received after posting isn't on that bill's statement. It shows on the next one.",
        ],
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
          { text: "Press the bill number to see its readings, charges and dates." },
          { text: "Press Resolve and choose the outcome. If the bill is correct, or the consumer withdrew it, write a note and the dispute closes." },
          { text: "If it was billed too much or too little, enter the correct charges. The difference goes for approval as a credit or debit memo: charges of 177.00 that should be 120.00 make a credit memo of 57.00." },
          { text: "The dispute stays open while the memo waits, and closes by itself once it is approved. If the memo is rejected or cancelled, resolve the dispute again.", link: { label: "Adjustments", to: "/adjustments" } },
        ],
        tips: [
          "Correct charges means this bill's own charges. Dispute a previous balance on the bill it came from.",
          "A memo corrects what is owed, not the meter reading. If the reading was wrong, check the next one before billing.",
          "Only one memo on a bill can wait at a time when you resolve a dispute.",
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
    summary: "Whose deposit or advance payment you hold, and how much in all.",
    purpose: ["A deposit is the consumer's money, held until the account is closed. It is not income.", "An advance payment is what a consumer paid beyond what they owed. Their next bills use it, so it is listed apart from the deposits."],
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
      {
        heading: "See advance payments",
        steps: [
          { text: "Open the Advance payments tab. It shows what each consumer still has in advance now, from payments, credit memos and opening balances." },
          { text: "For every advance payment in a date range, used or not, open the report.", link: { label: "Advance payments", to: "/reports/advance-payments" } },
        ],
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
        heading: "When a consumer promises to pay",
        body: ["Record the day and they are not listed for disconnection until it has passed."],
        steps: [
          { text: "Under For disconnection press the calendar icon beside the consumer. Or open the consumer's page and press Promise to pay in the Service card.", link: { label: "For disconnection", to: "/disconnections/due" } },
          { text: "Enter the day and the amount. How far ahead the day can be is set in Settings: 30 days unless you change it.", link: { label: "Disconnection settings", to: "/settings/disconnection" } },
          { text: "Follow it in the Promised to pay tab. It becomes Kept once the payments recorded reach the amount, and Not kept when the day passes without them." },
        ],
        tips: [
          "The day after, a consumer whose bill is still unpaid is back on the list by themselves, marked when the promise was not kept.",
          "To change a promise, cancel it and record a new one.",
          "If a work order is already in progress, cancel or reject it first.",
          "Penalties still apply. A violation or the consumer's own request can still be disconnected.",
        ],
      },
      {
        heading: "When a consumer asks to be disconnected",
        body: ["Moving out, repairs, a house left empty or any other reason. No overdue bill or notice is needed."],
        steps: [
          { text: "Under Disconnection orders press New application and choose the consumer. Or open the consumer's page and press Disconnect in the Service card.", link: { label: "Disconnection orders", to: "/disconnections" } },
          { text: "Choose why, and enter who applied. If they want the service until a certain day, enter it: it can't be cut before then." },
          { text: "Submit it. The application opens in a new tab: print it and have the applicant sign." },
          { text: "Someone else approves it. The crew then cuts the service and takes the last reading, as with any order." },
        ],
        tips: [
          "Anything still owed stays on the account, and the last usage is added to it.",
          "To come back, the consumer pays what is owed and the reconnection fee, if you charge one. If they leave for good, close the account from the consumer's page.",
          "To print the application again, press the printer icon on the order. For a form to complete by hand, press Print blank application under Disconnection orders.",
          "For a violation, such as a tampered meter, choose Violation and say what it is.",
        ],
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
        steps: [
          { text: "Open All reports, choose a section or search, and pick one. To open one you use often from the side menu, pin it with the star beside its name. Ctrl K finds a report from any page.", link: { label: "All reports", to: "/reports" } },
          { text: "Choose the billing period, the dates or the consumer, when the report asks for one." },
          { text: "Click a figure or name shown as a link to see what it is made of: a total opens the list behind it, and a list opens the consumer, the bill or the receipt. Press Back to return, or Show everything to see the whole list." },
          { text: "Use PDF to open it ready to print, or Export to Excel to work on the numbers. CSV is for loading it into another system." },
        ],
      },
      {
        heading: "Which one to use",
        steps: [
          { text: "Before posting bills: the Proof list shows every bill of the month on one line, drafts too." },
          { text: "At the end of the day: Daily cash shows what each cashier should hold and what was counted, and Collections by cashier what each received." },
          { text: "At the end of the month: the Receivable summary shows what was owed at the start, what was added and paid, and what was owed at the end, by zone. Ending balances shows the same for each consumer." },
          { text: "To follow up on debts: Delinquent consumers lists who is past the due date, the longest first. Choose a zone or a route to give a collector only their own." },
          { text: "After reading the meters: High use and possible leaks lists who used far more than usual. Two or more high readings in a row are marked as a possible leak, so you can tell the consumer to check their pipes." },
          { text: "For the water lost: Water balance compares what was produced with what was billed, by zone where the zone has its own meter.", link: { label: "Water produced", to: "/production" } },
          { text: "Figures for regulators gathers the month's connections, water, billing and collections, to copy into the form your regulator gives you. It is not an official form." },
        ],
      },
      {
        heading: "Have a report emailed by itself",
        steps: [
          { text: "Open Scheduled reports and choose Schedule a report.", link: { label: "Scheduled reports", to: "/reports/scheduled" } },
          { text: "Choose the report, the file, how often and at what time. A daily one is about the day before, a weekly one about the 7 days before, a monthly one about the month before." },
          { text: "Choose who receives it. Only members who may export reports can, and someone who loses that permission stops receiving it." },
          { text: "Send now sends it at once, to check it. If one could not be sent, the reason shows under Last sent." },
        ],
      },
    ],
    related: ["analytics"],
  },
  {
    id: "analytics",
    title: "Read the analytics",
    audience: "billing",
    chapter: "Follow-up",
    summary: "The dashboard's charts, and charts of billing, collections, debts, classifications, water, service, corrections and approvals, and the records behind each figure.",
    permission: "waterworks:Water Reports:View",
    paths: ["/analytics", "/dashboard"],
    sections: [
      {
        heading: "What the dashboard shows",
        steps: [
          { text: "At the top: collected today and this month, overdue debts and active consumers.", link: { label: "Dashboard", to: "/dashboard" } },
          { text: "Charts of the last 12 months: billed and collected, water billed, and collected by channel. Owed by age and consumers by status show today." },
          { text: "Below them: meters read this month by zone, work waiting for someone, and the latest payments." },
          { text: "Click a bar to open what it is made of on its Analytics page, or a consumer count to open its list." },
        ],
      },
      {
        heading: "What each page shows",
        steps: [
          { text: "Billing: what the bills charged, who was charged, how much is still unpaid, and why consumers were not billed.", link: { label: "Billing", to: "/analytics/billing" } },
          { text: "Collections: what was paid and by which channel, how much of the billing it covers, and which bills are paid on time.", link: { label: "Collections", to: "/analytics/collections" } },
          { text: "Receivables: who owes today and for how long, and what was owed at each month's end.", link: { label: "Receivables", to: "/analytics/receivables" } },
          { text: "Classifications: how many of your consumers each classification is, beside its share of the water, the billing and what is owed.", link: { label: "Classifications", to: "/analytics/classifications" } },
          { text: "Water and readings: water billed, meters read and not read, and readings that needed a second look.", link: { label: "Water and readings", to: "/analytics/water" } },
          { text: "Service: applications, new connections, disconnections and reconnections.", link: { label: "Service", to: "/analytics/service" } },
          { text: "Corrections: discounts, memos and bill disputes.", link: { label: "Corrections", to: "/analytics/corrections" } },
          { text: "Approvals: what was asked for, how it was decided, and how long it took.", link: { label: "Approvals", to: "/analytics/approvals" } },
        ],
      },
      {
        heading: "See what a figure is made of",
        steps: [
          { text: "Click a headline figure, a bar, or a point on a line. A list opens with its records and their total." },
          { text: "Click a record to open the consumer's page. Go back in the browser to return to the list." },
          { text: "Click Table on a chart to read the exact amounts. They can be clicked too." },
        ],
      },
      {
        heading: "Choose the period and who is counted",
        body: [
          "Dates start at the last 12 months, and at most 24 months are shown. Filter by zone or classification to see only those consumers.",
          "The change under a figure compares it with the same number of months just before. A month still going on is compared with the same days of the earlier month.",
          "Export to Excel saves the figures of the page with the dates and filters you chose.",
        ],
      },
      {
        heading: "How it counts",
        tips: [
          "Payments and credits go to the oldest charge first, so a payment may settle an earlier bill and leave the newest one unpaid.",
          "Memos show in the month they were approved, not the month of the bill they correct.",
          "A consumer who moved to another zone or classification counts in the one they are in now, also for earlier months.",
        ],
      },
    ],
    related: ["reports"],
  },
];

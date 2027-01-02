import type { HelpArticle } from "../models/help-article.model";

export const SETUP_ARTICLES: HelpArticle[] = [
  {
    id: "setup-structure",
    title: "Barangays, zones and routes",
    audience: "setup",
    chapter: "Setup",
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
          { text: "Add the routes of each zone." },
        ],
        tips: ["Plan zones around reading days: all consumers read on the same days belong in one zone."],
      },
      {
        heading: "Put them in walking order",
        steps: [
          { text: "Give each zone and route an order number. Lists, reading sheets, printed bills and disconnection notices follow it.", link: { label: "Structure", to: "/structure" } },
          { text: "In Routes, press Arrange consumers on a route. Drag the consumers into the order the reader walks them, or type a place number. To go on to another route, choose it at the top or use the arrows beside it." },
          { text: "The map beside the list joins the consumers in the order you set and redraws as you move them. A line that crosses back and forth shows someone out of place: click their number to find them in the list." },
          { text: "Press Reverse direction if the reader now starts from the other end, then Save order." },
        ],
        tips: ["Numbers go 10, 20, 30. To put a new connection between two neighbors, choose the first of them under After which consumer when you add it."],
      },
    ],
    related: ["setup-periods"],
  },
  {
    id: "setup-master-data",
    title: "Classifications, meter brands, payment apps and fee types",
    audience: "setup",
    chapter: "Setup",
    summary: "The lists consumers, meters, payments and connection fees choose from.",
    purpose: ["Rates, fees and charges can differ by classification (Residential, Commercial, ...). Set the lists before the rates."],
    permission: "waterworks:Master Data:View",
    paths: ["/master-data"],
    sections: [
      {
        heading: "Keep the lists",
        steps: [
          { text: "Check the classifications. Residential, Commercial, Industrial and Government are there to start; rename or add your own." },
          { text: "Add the meter brands you use." },
          { text: "Check the payment apps. GCash, Maya, Bayad and M Lhuillier are there to start; add any other where consumers pay you as a biller." },
          { text: "Check the fee types: what a new connection can be charged for, or a deposit held for it. Their amounts are set in Charges, in the Connection fees section.", link: { label: "Connection fees", to: "/charges/connection-fees" } },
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
    chapter: "Setup",
    summary: "The tariff: what a consumption costs, per classification.",
    purpose: ["The rate decides the water charge on every bill. A change of tariff is a new rate set from a date, so old bills can always be explained.", "A location starts with an example, Starting water rates, with a price list for Residential, Commercial, Industrial and Government. Put your approved prices in it before the first bill."],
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
    title: "Charges: surcharges, penalties, discounts and connection fees",
    audience: "setup",
    chapter: "Setup",
    summary: "Everything a bill charges besides the water, named your way and tried before saving.",
    purpose: ["A location decides what extra charges, late-payment penalties and discounts its bills carry. All of it is data you can change, not fixed in the system."],
    permission: ["waterworks:Rates:View", "waterworks:Location Settings:View", "waterworks:Discount:View"],
    paths: ["/charges"],
    sections: [
      {
        heading: "Three kinds of charge, and E-VAT",
        steps: [
          { text: "Surcharges: add-on charges such as garbage or sewer. A fixed amount, or a percentage of the water charge with an optional minimum and maximum." },
          { text: "Penalties: late-payment charges on an overdue earlier bill. Every location starts with one, 5% of what is unpaid, charged once; change it or turn it off. You can have several, each with its own name, percentage or fixed amount, grace days, how often it repeats, cap, dates and classification." },
          { text: "Discount types: senior citizen, PWD, solo parent, lifeline, or your own. Percent or fixed, a consumption limit, the documents needed, how long an approval lasts, and whether it combines with other discounts." },
        ],
      },
      {
        heading: "Early payment incentives",
        steps: [
          { text: "In the Early payment section, press New incentive. Choose what to reward: paying before the due date, or paying months ahead.", link: { label: "Early payment", to: "/charges/early-payment" } },
          { text: "Set how early, then a percentage of the water charge or a fixed amount, and the most one bill can earn." },
          { text: "Set the first bill date it is for. Bills dated earlier earn nothing." },
        ],
        body: [
          "Every location starts with one: 5% of the water charge for a bill paid in full at least 5 days before its due date. Change it or turn it off here. The statement's Remarks show what the bill can earn, and its notes the last day to pay.",
          "The cashier and payment partners collect the full amount of the bill. The payment that settles it in time credits the incentive to the account at once, and the next bill is that much lower. With 2%, a bill with a 378.00 water charge paid early earns 7.56. A bill covered by money paid in advance gets it as a line of the next bill instead.",
          "Months ahead is checked for each bill. With 1 month, a consumer who pays in advance on January 10 earns it on every bill that payment covers in full and that is due on or after February 10.",
        ],
        tips: [
          "The bill has to be paid in full, together with anything older. A bill settled only by a credit memo earns nothing.",
          "Each bill earns one incentive: the one that gives the most.",
          "Leave enough days between the bill date and the due date. A bill dated only 2 days before it is due, with a 5-day rule, earns the incentive only if it is paid on its bill date.",
          "Reversing the payment takes its credit back too. An incentive given as a line of a posted bill is corrected with a debit memo.",
          "Reports, Early payment incentives lists what was given.",
        ],
      },
      {
        heading: "E-VAT",
        body: ["Every location starts with E-VAT, 12% of the water charge after discounts, on the bill of every consumer. Seniors and PWD pay it too, on their discounted charge, unless you turn on No E-VAT on their discount type. E-VAT comes back when the discount ends, or on a bill over its consumption limit.", "Change the rate, or turn it off if the location is VAT exempt, in the E-VAT section. To leave one consumer out for good, edit that consumer and tick Exempt from VAT under Billing: the bill then shows E-VAT (exempt) at 0.00."],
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
        heading: "Connection fees",
        body: ["The Connection fees section is the fee schedule: it lists what new connections pay: the connection fee, the meter, a deposit. Each line is a fee chosen from your list, its amount, and optionally a classification it is limited to."],
        steps: [
          { text: "Choose the fee, then enter its amount. Its name appears on the application and the consumer's bill." },
          { text: "A fee that isn't in the list is added with Add a fee type at the top of the list, or under Master data, with its code, name and whether it is a deposit: held for the consumer rather than kept as income.", link: { label: "Fee types", to: "/master-data/fee-types" } },
          { text: "The same fee can have a different amount for each classification: add one line for each." },
          { text: "Turn a fee off to stop charging it to new applications without losing it." },
        ],
      },
      {
        heading: "Presets and your words",
        body: ["The Presets section is your own list of starting points. Change, remove or add your own, or keep any charge as a preset from its More menu. The amounts in the starters are examples: check them against the law or ordinance that applies to you. Your words renames the three categories (for example Penalty to Late fee)."],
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
    chapter: "Setup",
    summary: "One period a month, with its own dates for every zone.",
    permission: "waterworks:Billing Schedule:View",
    paths: ["/periods"],
    purpose: ["Zones are read on different days, so every zone has its own calendar inside the month's period: reading, bill date, due date, penalty date and disconnection date. Penalties and disconnection follow these dates."],
    sections: [
      {
        heading: "Plan the month",
        steps: [
          { text: "Add the period for the month.", link: { label: "Billing periods", to: "/periods" } },
          { text: "For the first month, open it and set each zone's dates, and who reads it." },
          { text: "For the months after, leave the copy box ticked when you add the period. Every zone gets its last dates and reader, moved to the new month." },
          { text: "Check the copied dates and change any that fall on a holiday or weekend." },
        ],
        tips: [
          "Added the wrong month? Press Remove on its row. It shows only while the month is open and has no readings, bills or water production.",
          "The penalty date is the last day to pay without a late charge. What is unpaid at the end of it is charged on the next bill, even if it is paid before that bill is made.",
          "Keep the penalty date before the next month's bill date. Otherwise the late charge waits one more bill.",
        ],
      },
      {
        heading: "Lock the month",
        steps: [
          { text: "Post every bill, then open the period and press Lock the month.", link: { label: "Billing periods", to: "/periods" } },
          { text: "If some consumers have no bill, they are listed with the reason. Fix them and bill them first if you can." },
          { text: "To lock anyway, write why and choose what happens to water that was already read: add it to the next bill, or don't charge it." },
        ],
        tips: [
          "Don't charge it covers only water that was read that month. If the meter was not read, the next reading still includes that water.",
          "Months locked before this choice existed count as not charged.",
          "Reopening a locked month needs a reason, which is kept on the record.",
        ],
      },
    ],
    related: ["readings"],
  },
  {
    id: "setup-bill-layout",
    title: "What a bill says: header and footer",
    audience: "setup",
    chapter: "Setup",
    summary: "The lines a bill carries besides its figures.",
    permission: "waterworks:Location Settings:View",
    paths: ["/settings/bill-layout"],
    sections: [
      {
        heading: "Set the lines",
        steps: [
          { text: "Write the header (under the location's name), the notice (under the customer's details) and the footer of the statement.", link: { label: "Bill layout", to: "/settings/bill-layout" } },
          { text: "The preview shows a sample statement with your lines marked in yellow. It changes as you type, before you save. The yellow never prints." },
          { text: "The location's name, address and tax numbers come from your company details in the Admin app and are never copied here." },
        ],
      },
    ],
  },
  {
    id: "setup-import",
    title: "Importing from Excel and moving in",
    audience: "setup",
    chapter: "Setup",
    summary: "Load your places, lists, meters, charges and consumers from Excel files, with their last readings, unpaid balances, installments and discounts.",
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
          { text: "For one consumer at a time, use New consumer and fill in Meter and last reading, and Opening balance.", link: { label: "New consumer", to: "/consumers/new" } },
        ],
        tips: [
          "Enter one total balance per consumer, with penalties already included: none are added to it. A negative amount is an advance.",
          "An opening balance is entered once. Correct it with a debit or credit memo.",
          "A file that already has everything on one sheet loads through Consumer details.",
        ],
      },
      {
        heading: "Installments and discounts they already have",
        body: ["Load these before the first bills, because both change them."],
        steps: [
          { text: "Installments still being paid holds connection fees, repairs and promissory notes: the amount per bill and how many bills are left. Write Until stopped for one without an end.", link: { label: "Installments still being paid", to: "/import/consumer-installments" } },
          { text: "Discounts already given holds the seniors, PWD and others who had a discount before. Write All under Documents if you have every document the discount needs.", link: { label: "Discounts already given", to: "/import/consumer-discounts" } },
        ],
        tips: [
          "Leave what is still to be paid by installment out of the unpaid balance, or it is charged twice.",
          "Bills count the installments from 1 again: 4 bills left shows as 1 of 4.",
          "These discounts come in approved, without going through your approval steps. New applications still do.",
        ],
      },
      {
        heading: "Deposits you already hold",
        body: ["Load the deposits consumers paid before, so they are given back when an account is closed."],
        steps: [
          { text: "Give the account number and the amount you still hold; the date and the old receipt number help you find it later.", link: { label: "Deposits already held", to: "/import/consumer-deposits" } },
        ],
        tips: ["A deposit is not a charge or a payment: it changes no balance, so don't take it off the unpaid balance yourself."],
      },
      {
        heading: "The Migration page",
        body: ["Migration lists the steps in order and what is still missing. It stays at the top of the menu until the owner or a location manager declares the migration complete."],
      },
    ],
  },
  {
    id: "setup-settings",
    title: "Settings",
    audience: "setup",
    chapter: "Setup",
    summary: "What the bill says, and the rules for unbilled months, disputes, aging, disconnection, transfers, repairs and approvals.",
    permission: "waterworks:Location Settings:View",
    paths: ["/settings"],
    sections: [
      {
        heading: "Change a setting",
        steps: [
          { text: "Open Settings with the gear at the top right, or under Setup. Choose a section on the left, change it and press Save.", link: { label: "Settings", to: "/settings" } },
          { text: "Bill layout: the lines printed under the name, under the customer's details and at the foot of the bill.", link: { label: "Bill layout", to: "/settings/bill-layout" } },
          { text: "Unbilled months: whether a skipped month goes on the next bill, and how it is priced.", link: { label: "Unbilled months", to: "/settings/unbilled" } },
          { text: "Bill disputes: whether an open dispute holds the bill's late-payment penalty and the consumer's disconnection.", link: { label: "Bill disputes", to: "/settings/disputes" } },
          { text: "Aging: the day groups of the Aging page.", link: { label: "Aging", to: "/settings/aging" } },
          { text: "Disconnection: the smallest overdue amount, the notice period, the longest promise to pay, the days nobody is cut and the reconnection fee.", link: { label: "Disconnection", to: "/settings/disconnection" } },
          { text: "Transfers: which steps a move goes through, what is paid first, the fees, the last usage and the documents to ask for.", link: { label: "Transfers", to: "/settings/transfers" } },
          { text: "Repairs: from what estimate a job order needs approval, how the work is checked, and how deadlines count.", link: { label: "Repairs", to: "/settings/repairs" } },
          { text: "Approvals: whether Owners and Admins may decide any step, and when a request is overdue.", link: { label: "Approvals", to: "/settings/approvals" } },
        ],
        tips: ["The company's name, logo and contact details are set in Admin."],
      },
    ],
    related: ["setup-bill-layout", "disputes", "follow-up", "disconnection", "transfers", "setup-repairs", "setup-approval-workflows"],
  },
  {
    id: "setup-approval-workflows",
    title: "Approval workflows",
    audience: "setup",
    chapter: "Setup",
    summary: "Who approves what, step by step.",
    purpose: ["Without a workflow, one person with the approve permission decides a request. A workflow adds steps, named approvers, reminders and escalation for credit and debit memos, discounts, new connections, disconnections, connection transfers and job orders."],
    permission: "waterworks:Location Settings:View",
    paths: ["/approvals/workflows"],
    sections: [
      {
        heading: "Make a workflow",
        steps: [
          { text: "Press New workflow (it opens on its own page) and choose what it is for. For memos, connections, transfers and job orders you can set the amount it applies from; the highest matching workflow wins." },
          { text: "Add steps. Each step names its approvers (a permission, roles or people) and how many approvals it needs." },
          { text: "Fold or open steps, and reorder them with the arrows. A request goes through the steps in order." },
          { text: "Optionally set reminders and an escalation person under Reminders and escalation." },
        ],
        tips: [
          "Owner and Admin override lets an Owner or Admin decide any step. Turn it on or off in Settings, under Setup.",
          "A workflow with requests waiting cannot be edited. Switch it off and add a new one.",
        ],
      },
    ],
    related: ["approve-requests"],
  },
];

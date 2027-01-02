import type { HelpArticle } from "../models/help-article.model";

export const CASHIER_ARTICLES: HelpArticle[] = [
  {
    id: "cashiering",
    title: "Receiving payments and closing your drawer",
    audience: "cashier",
    chapter: "Payments",
    summary: "Open a session, receive payments oldest bill first, and close at the end of the day.",
    purpose: ["Every payment is received inside a cash session, so each cashier's drawer can be counted against what it should hold."],
    permission: ["waterworks:Cashiering:Receive", "waterworks:Cashiering:View"],
    paths: ["/cashiering"],
    sections: [
      {
        heading: "Receive a payment",
        steps: [
          { text: "Open the Cashier counter and open your session with the opening float.", link: { label: "Cashier counter", to: "/cashiering/counter" } },
          { text: "Find the consumer: type a name, account number or meter number, or press Show all to list everyone. With the keyboard: type, choose with the up and down arrows, and press Enter; Escape in the amount goes back to the search. Their open items are listed, oldest first. If you may view bills, click a bill to see its details." },
          { text: "Tick the bills to pay, and the amount is filled in; older bills are always included. Or type the amount received. Then choose how it was paid (cash, check, ...). If someone else pays, give the payor." },
          { text: "Confirm. The payment is applied to the oldest bill first and an official receipt is given." },
        ],
        tips: ["The date defaults to today. Backdating is limited by a location setting."],
      },
      {
        heading: "Close your drawer",
        steps: [
          { text: "At the end of the day, close your session and enter what you counted." },
          { text: "The difference against what the drawer should hold is recorded. Managers review it under Cash sessions.", link: { label: "Cash sessions", to: "/cashiering/sessions" } },
        ],
      },
      {
        heading: "Looking back",
        body: ["Payments lists every payment, from the counter and from payment apps (a cashier sees their own; a manager sees everyone's). Collections totals what was collected by day, channel and cashier; reversed payments are not counted."],
      },
      {
        heading: "A payment was reversed by mistake",
        body: ["On the Payments page, press Undo the reversal beside it and say why. The payment counts again with the same receipt number and date, and an early payment incentive it had earned comes back."],
        tips: [
          "For a cash payment, undo it before the session it was reversed in is closed. After that the drawer was counted, so receive the payment again instead.",
          "Penalties charged while it was reversed stay. Correct them with a credit memo.",
        ],
      },
    ],
  },
  {
    id: "app-payments",
    title: "Uploading payments from GCash and other apps",
    audience: "cashier",
    chapter: "Payments",
    summary: "Post payments made through apps where you are a biller, from one filled-in file.",
    purpose: ["Consumers who pay through GCash, Maya, Bayad or M Lhuillier never reach your counter. Upload those payments so their bills are marked paid."],
    permission: ["waterworks:Cashiering:Receive"],
    paths: ["/cashiering/payments"],
    sections: [
      {
        heading: "Upload the payments",
        steps: [
          { text: "On the Payments page, press Upload app payments and download the template.", link: { label: "Upload app payments", to: "/import/biller-payments" } },
          { text: "Copy each payment from the app's report: the app, account number, consumer name, amount, payment date and the app's reference number. Choose the account number from its dropdown and the name is filled in, or choose the name first and the account dropdown shows only that person's accounts. The account number decides who is credited; the name is only checked against it. Give the bill amount, without the app's fee." },
          { text: "Choose the file and press Check the file. Compare the total per app with the app's report." },
          { text: "Correct the rows with problems, then post. You can also post the good rows and leave the others for later." },
        ],
        tips: [
          "Download the template again after adding consumers, so the dropdowns have them.",
          "Put the name from the app's report over the one filled in to be warned when an account number belongs to someone else.",
          "A reference number posts only once per app, so uploading the same payment again is stopped.",
          "No cash session is needed, and these payments don't count in your drawer. Their numbers start with EP-, apart from the official receipts.",
        ],
      },
      {
        heading: "A payment went to the wrong account",
        body: ["Reverse it on the Payments page, then upload it again with the right account number. The reference number is free again after the reversal."],
      },
      {
        heading: "Another payment app",
        body: ["Add it under Master data, in the Payment apps section. It then shows in the template's dropdown."],
      },
    ],
  },
];

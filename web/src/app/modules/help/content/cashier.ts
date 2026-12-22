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
          { text: "Find the consumer. Their open items are listed, oldest first." },
          { text: "Enter the amount received and how it was paid (cash, check, ...). If someone else pays, give the payor." },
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
        body: ["Payments lists every official receipt (a cashier sees their own; a manager sees everyone's). Collections totals what was collected by day, channel and cashier; reversed payments are not counted."],
      },
    ],
  },
];

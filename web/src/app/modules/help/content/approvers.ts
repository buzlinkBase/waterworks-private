import type { HelpArticle } from "../models/help-article.model";

// Anyone who can approve at least one kind of request.
const APPROVE_PERMISSIONS = [
  "waterworks:Adjustment:Approve",
  "waterworks:Discount:Approve",
  "waterworks:Service Application:Approve",
  "waterworks:Disconnection:Approve",
  "waterworks:Job Order:Approve",
];

export const APPROVER_ARTICLES: HelpArticle[] = [
  {
    id: "approve-requests",
    title: "Approving or declining requests",
    audience: "approver",
    chapter: "Approving",
    summary: "Find what is waiting on you, decide it, and follow multi-step approvals.",
    purpose: ["Credit and debit memos, discount enrollments, new connections, disconnections, connection transfers and costly job orders only take effect once approved."],
    permission: [...APPROVE_PERMISSIONS, "waterworks:Location Settings:View"],
    paths: ["/approvals"],
    sections: [
      {
        heading: "Decide what is waiting",
        steps: [
          { text: "Open the Approvals inbox. It lists what is waiting for you, overdue first.", link: { label: "Inbox", to: "/approvals/inbox" } },
          { text: "Open a request, add a note if one is required, and approve or decline. A declined request needs a reason." },
          { text: "On a multi-step workflow, your decision completes your step and the request moves on to the next." },
        ],
        tips: ["A request is overdue after the number of hours set in the approval workflow settings."],
      },
      {
        heading: "While you are away",
        steps: [{ text: "Hand your approvals to someone else for a while under Delegations.", link: { label: "Delegations", to: "/approvals/delegations" } }],
      },
    ],
    related: ["setup-approval-workflows"],
  },
];

import type { HelpArticle } from "../models/help-article.model";

export const MAINTENANCE_ARTICLES: HelpArticle[] = [
  {
    id: "report-a-problem",
    title: "Reporting a problem",
    audience: "maintenance",
    chapter: "Repairs",
    summary: "Record a leak, no water, a faulty meter or any other problem, and decide what is done about it.",
    purpose: ["Every problem gets a number, so the person who reported it can be told where it stands and nothing is forgotten."],
    permission: ["waterworks:Service Request:View"],
    paths: ["/service-requests"],
    sections: [
      {
        heading: "Record it",
        steps: [
          { text: "Open Service requests and press Report a problem. You can also start from the consumer's page, or from a reading with a warning in Review readings.", link: { label: "Service requests", to: "/service-requests" } },
          { text: "Choose the kind of problem and say where it is: a consumer, an asset, or an address with a pin on the map." },
          { text: "Look at what may be the same problem: open reports and jobs nearby, or for the same consumer, are listed as you fill in the form. Save the report even if there is one, so this caller is told too." },
        ],
      },
      {
        heading: "Decide what is done",
        steps: [
          { text: "Make a job order when someone has to go. Its crew, checklist and estimate are filled in there." },
          { text: "Put it under a job that is already out when a crew is already on it. One job can settle many reports." },
          { text: "Use Same as another report for a second report of the same problem. It is settled along with the first." },
          { text: "Close it without a job when nothing has to be done. Give the reason: it shows in the reports." },
        ],
        tips: [
          "A report is settled by itself when its job is checked and closed. When the job is cancelled or turned down, the report waits for a decision again.",
          "Mark as seen shows the caller's report was read, before a decision is made.",
        ],
      },
    ],
    related: ["job-orders"],
  },
  {
    id: "job-orders",
    title: "Running job orders",
    audience: "maintenance",
    chapter: "Repairs",
    summary: "Plan, assign, follow, check and close repairs, and charge the consumer when it is theirs to pay.",
    purpose: ["A job order follows one repair from the plan to the checked and costed result. Every step is kept in its timeline."],
    permission: ["waterworks:Job Order:View"],
    paths: ["/job-orders"],
    sections: [
      {
        heading: "From plan to finished",
        steps: [
          { text: "Make the job from a service request, or press New job order. Add the materials, labor and other costs you expect: together they are the estimate.", link: { label: "Job orders", to: "/job-orders" } },
          { text: "If its estimate needs approval, it waits for the approver. An emergency may start first when your settings allow it, and is listed in its own report." },
          { text: "Assign a crew, a technician or both, and the day. The technician is chosen from the employees in Admin; the job shows on My jobs if they sign in. Giving it to someone else later keeps the history." },
          { text: "The crew starts the work, holds it when something is missing, and finishes it with what was used and found." },
          { text: "Check the work. If it is right the job closes; if not, send it back and say what is still wrong." },
        ],
        tips: [
          "Each problem type has hours to start and to finish. Jobs past them are marked Late everywhere.",
          "The board shows the open jobs by status and the map shows where they are. Print the day sheet for a crew with its jobs of the day.",
          "When it is the faulty meter of a consumer, the crew can record the new meter while finishing. The old meter's last usage is charged, as with Take off.",
        ],
      },
      {
        heading: "Charge the consumer",
        steps: [
          { text: "Mark the job as paid by the consumer when they caused the damage or it is their side of the line." },
          { text: "After the job is closed, press Charge the consumer: once, added to what they owe, or in installments on the next bills." },
          { text: "Take the charge back if it was wrong. That can't be done once any of it is paid or on a bill." },
        ],
        tips: ["An account can't be closed while it has an open job the consumer pays for."],
      },
      {
        heading: "Watch how it goes",
        body: ["The Dashboard shows what is open, late and not assigned. Under All reports, Maintenance has the registers, deadlines, turnaround, costs, materials, crews, repeat repairs, leaks and more. Click a figure to see the jobs behind it."],
      },
    ],
    related: ["report-a-problem", "my-jobs", "setup-repairs"],
  },
  {
    id: "my-jobs",
    title: "Doing a job in the field",
    audience: "maintenance",
    chapter: "Repairs",
    summary: "For technicians: find your jobs, start, hold and finish them on your phone.",
    permission: ["waterworks:Job Order:Execute"],
    paths: ["/my-jobs"],
    sections: [
      {
        heading: "Your jobs",
        steps: [
          { text: "Open My jobs. It lists what is given to you or to your crew.", link: { label: "My jobs", to: "/my-jobs" } },
          { text: "Open a job to see the place, who to look for, the checklist and the materials planned." },
          { text: "Press Start when you begin. Tick each line of the checklist as it is done." },
          { text: "Put it on hold if you can't go on, and say why: materials, weather, no access, a permit. Resume when you can." },
          { text: "Press Finish and fill in the cause, what you did, the materials and other costs, the hours of each person (your crew and the hours worked are already filled in), and how much water was lost if it was a leak." },
        ],
        tips: [
          "You need a connection to save. If there is none, write it on the printed form and enter it later with the real time.",
          "If the work is sent back, the job is on your list again with what is still wrong.",
        ],
      },
    ],
    related: ["job-orders"],
  },
  {
    id: "preventive-maintenance",
    title: "Assets and schedules",
    audience: "maintenance",
    chapter: "Maintenance",
    summary: "List your pumps, tanks, valves and lines, and have their care come back by itself.",
    permission: ["waterworks:Maintenance:View"],
    paths: ["/maintenance/assets", "/maintenance/schedules"],
    sections: [
      {
        heading: "List what you take care of",
        steps: [
          { text: "Add each source, pump, tank, valve, hydrant and main with its zone and pin. Its page then shows its repairs, cost and schedules.", link: { label: "Assets", to: "/maintenance/assets" } },
          { text: "Change its condition as it ages. One that is out of use stays on the list with its history." },
        ],
        tips: ["Each asset is also in Admin, under Shared Records, where its name, address, specification and manufacturer can be changed too. If you use Accounting, finance can link a fixed asset to it. Its price here is not sent."],
      },
      {
        heading: "Have the care come back",
        steps: [
          { text: "Add a schedule for an asset or a zone: what is done, how often, and the next due date.", link: { label: "Schedules", to: "/maintenance/schedules" } },
          { text: "A job order is made a few days ahead, as many as you set. You can also press Make the due jobs now." },
          { text: "Count the next date from the day it was due to keep a fixed calendar, or from the day it was done for care that depends on use." },
        ],
        tips: ["While a job of the schedule is still open no second one is made. The Preventive maintenance report shows the dates passed over."],
      },
    ],
    related: ["job-orders"],
  },
  {
    id: "water-interruptions",
    title: "Announcing a water interruption",
    audience: "maintenance",
    chapter: "Maintenance",
    summary: "Record when and where the water goes off, email the consumers, print the notice, and record when it is back.",
    permission: ["waterworks:Maintenance:View"],
    paths: ["/maintenance/interruptions"],
    sections: [
      {
        heading: "Before, during and after",
        steps: [
          { text: "Press Announce an interruption. Give the reason, the zones, when the water goes off and when you expect it back. You can also start from the job order.", link: { label: "Water interruptions", to: "/maintenance/interruptions" } },
          { text: "Keep Email the consumers in these zones ticked to email the active consumers there who have an address and are set to get these emails. They are emailed again if the times or zones change, when the water is back, and if it is cancelled." },
          { text: "Print the notice and post it in the zones, for those without an email." },
          { text: "Press The water is back when it is, with the real time. The reports count the hours and the consumers affected." },
        ],
        tips: ["Cancel only one that did not happen.", "Consumers get no such emails at first. For one who wants them, edit the consumer and untick No emails about water interruptions.", "The list shows how many addresses were emailed. That means handed over for sending, not that each one was read. Text messages are not part of this yet."],
      },
    ],
    related: ["job-orders"],
  },
  {
    id: "setup-repairs",
    title: "Setting up repairs",
    audience: "maintenance",
    chapter: "Setup",
    summary: "Problem types and deadlines, materials, crews, and the rules for approval and checking.",
    permission: ["waterworks:Maintenance:View", "waterworks:Location Settings:View"],
    paths: ["/settings/repairs", "/master-data/problem-types", "/master-data/materials", "/master-data/crews"],
    sections: [
      {
        heading: "The lists",
        steps: [
          { text: "Check the problem types. The usual ones are there to start, with the hours to start and to finish for each priority. Change them to what you promise.", link: { label: "Problem types", to: "/master-data/problem-types" } },
          { text: "Set the price of the materials your crews use, and add what is missing. They are the company's items, the same ones as in Admin and its other apps; only the price is kept here. A job keeps the price of its day.", link: { label: "Materials", to: "/master-data/materials" } },
          { text: "Add the crews and choose their people from the employees in Admin. Someone new is added there first. Jobs show on My jobs for those who sign in with the email of their employee record. The hourly rate gives the labor cost.", link: { label: "Crews", to: "/master-data/crews" } },
        ],
        tips: ["Set the cost to produce 1 m³ in Settings, Repairs, and every leak shows what its lost water cost, beside the cost of the work.", "Materials are a price list. Stock on hand is not counted."],
      },
      {
        heading: "The rules",
        steps: [
          { text: "In Settings, under Repairs, set from what estimate a job needs approval, and whether emergencies may start first.", link: { label: "Repairs", to: "/settings/repairs" } },
          { text: "Choose whether someone else must check the work, whether the whole checklist must be ticked, and whether time on hold counts against the deadline." },
        ],
        tips: ["Give Maintenance Supervisor to who runs the repairs and Technician to the crew, in Admin."],
      },
    ],
    related: ["job-orders", "setup-approval-workflows"],
  },
];

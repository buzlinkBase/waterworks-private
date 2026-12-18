import type { LocationStatus } from "../models/location-status.model";

export type SetupView = "ready" | "start" | "running" | "failed" | "ask-owner";

/** What the Home page shows for a location: the setup form, its progress, the failure, or the working app. */
export function getSetupView(status: LocationStatus, canSetUp: boolean): SetupView {
  if (!status.needsSetup) return "ready";
  if (status.state === "Running") return "running";
  if (!canSetUp) return "ask-owner";
  return status.state === "Failed" ? "failed" : "start";
}

export type StepState = "done" | "current" | "pending";

/** Each setup step with where it stands, for the progress list. */
export function stepProgress(status: LocationStatus): { step: string; state: StepState }[] {
  if (status.state === "Completed") return status.steps.map((step) => ({ step, state: "done" }));
  const at = status.step ? status.steps.indexOf(status.step) : -1;
  return status.steps.map((step, index) => ({
    step,
    state: at < 0 ? "pending" : index < at ? "done" : index === at ? "current" : "pending",
  }));
}

export type LocationSetupState =
  | "NotStarted"
  | "Running"
  | "Completed"
  | "Failed";

/** The current location's Water Works setup (the API's LocationStatus). */
export interface LocationStatus {
  state: LocationSetupState;
  /** The step the setup is on, or reached before it stopped. */
  step: string | null;
  error: string | null;
  startedAt: string | null;
  completedAt: string | null;
  seedVersion: number;
  /** The setup's steps, in order. */
  steps: string[];
  /** Not finished for the current release (or never started). */
  needsSetup: boolean;
}

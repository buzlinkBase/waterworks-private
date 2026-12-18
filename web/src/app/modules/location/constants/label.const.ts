export const LOCATION_LABEL = {
  SETUP_TITLE: "Set up this location",
  SETUP_INTRO:
    "Water Works needs a few starting records for this location before you can use it: its settings, consumer classes, number series and payment channels. Everything can be changed afterwards.",
  SETUP_BUTTON: "Set up this location",
  RETRY_BUTTON: "Try again",
  RUNNING_TITLE: "Setting up this location",
  FAILED_TITLE: "The setup stopped",
  ASK_OWNER:
    "This location has not been set up yet. Ask the owner or a location manager to open Water Works and set it up.",
  READY_TITLE: "This location is ready",
  READY_INTRO:
    "The starting records are in place. Here is what to do first.",
  STATUS_ERROR: "Couldn't load this location's status.",
} as const;

/** What each setup step is called on screen, by the API's step name. */
export const SETUP_STEP_LABEL: Record<string, string> = {
  profile: "Location profile",
  settings: "Settings and rules",
  classifications: "Consumer classes",
  "number-series": "Number series",
  "payment-channels": "Payment channels",
};

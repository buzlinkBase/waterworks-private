import type { RateMethod, RateScope, RateStatus } from "../models/rate.model";

export const METHOD_LABEL: Record<RateMethod, string> = {
  WholeUsageBracket: "Whole usage",
  Progressive: "Progressive",
};

export const METHOD_HELP: Record<RateMethod, string> = {
  WholeUsageBracket: "All cubic metres are charged at the rate of the tier the total falls in. 21 m³ in a 20–30 tier costs 21 × that tier's rate.",
  Progressive: "Each block of volume is charged at its own tier's rate. 21 m³ costs the first block, the second block, and 1 m³ of the third.",
};

export const SCOPE_LABEL: Record<RateScope, string> = {
  Location: "Whole location",
  Barangay: "A barangay",
  Zone: "A zone",
  Route: "A route",
  Consumer: "One consumer",
};

export const STATUS_COLOR: Record<RateStatus, string> = { Current: "green", Upcoming: "blue", Expired: "default", Inactive: "default" };

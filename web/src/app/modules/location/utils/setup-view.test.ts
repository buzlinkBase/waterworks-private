import { describe, expect, it } from "vitest";
import type { LocationStatus } from "../models/location-status.model";
import { getSetupView, stepProgress } from "./setup-view";

const STEPS = ["profile", "settings", "classifications"];

const status = (extra: Partial<LocationStatus>): LocationStatus => ({
  state: "NotStarted",
  step: null,
  error: null,
  startedAt: null,
  completedAt: null,
  seedVersion: 0,
  steps: STEPS,
  needsSetup: true,
  ...extra,
});

describe("getSetupView", () => {
  it("shows the working app once the location is set up", () => {
    expect(getSetupView(status({ state: "Completed", needsSetup: false }), false)).toBe("ready");
  });

  it("offers the setup to someone who may do it, and asks the owner otherwise", () => {
    expect(getSetupView(status({}), true)).toBe("start");
    expect(getSetupView(status({}), false)).toBe("ask-owner");
  });

  it("shows the progress to everyone while it runs", () => {
    expect(getSetupView(status({ state: "Running" }), true)).toBe("running");
    expect(getSetupView(status({ state: "Running" }), false)).toBe("running");
  });

  it("offers a retry after a failure, only to someone who may set up", () => {
    expect(getSetupView(status({ state: "Failed", error: "x" }), true)).toBe("failed");
    expect(getSetupView(status({ state: "Failed", error: "x" }), false)).toBe("ask-owner");
  });

  it("asks for setup again when a release added defaults", () => {
    expect(getSetupView(status({ state: "Completed", seedVersion: 1, needsSetup: true }), true)).toBe("start");
  });
});

describe("stepProgress", () => {
  it("marks the steps before the current one done", () => {
    expect(stepProgress(status({ state: "Running", step: "settings" }))).toEqual([
      { step: "profile", state: "done" },
      { step: "settings", state: "current" },
      { step: "classifications", state: "pending" },
    ]);
  });

  it("marks everything done when completed, and pending before the start", () => {
    expect(stepProgress(status({ state: "Completed", needsSetup: false })).every((s) => s.state === "done")).toBe(true);
    expect(stepProgress(status({})).every((s) => s.state === "pending")).toBe(true);
  });
});

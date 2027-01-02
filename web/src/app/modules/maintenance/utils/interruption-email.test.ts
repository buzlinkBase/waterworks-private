import { expect, it } from "vitest";
import { emailNote } from "./interruption-email";

const reach = { canSend: true, consumers: 180, reached: 42, optedOut: 3, addresses: 40 };
const now = { zones: 1, over: false, before: false };

it("says who an email reaches, and why it can't be sent", () => {
  expect(emailNote(reach, now)).toContain("42 of 180 active consumers will get it · 40 emails, as some share an address · 3 set to get none.");
  expect(emailNote({ ...reach, canSend: false }, now)).toContain("not set up");
  expect(emailNote(reach, { ...now, over: true })).toContain("already over");
  expect(emailNote(undefined, { ...now, zones: 0 })).toContain("Choose the zones");
});

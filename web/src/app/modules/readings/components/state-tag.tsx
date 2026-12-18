import { Tag } from "antd";
import type { ReadingState } from "../models/reading.model";

const COLOR: Record<ReadingState, string> = { None: "default", Entered: "blue", Approved: "green", Rejected: "red", Unread: "orange" };
const LABEL: Record<ReadingState, string> = { None: "To read", Entered: "Entered", Approved: "Approved", Rejected: "Rejected", Unread: "Not read" };

export function StateTag({ state }: { state: ReadingState }) {
  return <Tag color={COLOR[state]}>{LABEL[state]}</Tag>;
}

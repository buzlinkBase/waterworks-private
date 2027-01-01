import { Tag } from "antd";
import type { PromiseStatus } from "../models/disconnection.model";

const STATUS: Record<PromiseStatus, { label: string; color: string }> = {
  Waiting: { label: "Waiting", color: "gold" }, Kept: { label: "Kept", color: "green" }, Broken: { label: "Not kept", color: "red" }, Cancelled: { label: "Cancelled", color: "default" },
};

export const PROMISE_STATUS_OPTIONS = (Object.keys(STATUS) as PromiseStatus[]).map((value) => ({ value, label: STATUS[value].label }));

export function PromiseStatusTag({ status }: { status: PromiseStatus }) {
  return <Tag color={STATUS[status].color}>{STATUS[status].label}</Tag>;
}

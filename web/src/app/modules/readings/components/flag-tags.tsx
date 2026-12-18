import { Tag } from "antd";
import type { ReadingFlag } from "../models/reading.model";
import { FLAG_COLOR, FLAG_LABEL } from "../utils/reading-math";

export function FlagTags({ flags }: { flags: ReadingFlag[] }) {
  return <>{flags.map((f) => <Tag key={f} color={FLAG_COLOR[f]}>{FLAG_LABEL[f]}</Tag>)}</>;
}

import { Tag } from "antd";

export function ActiveTag({ active }: { active: boolean }) {
  return active ? <Tag color="green">Active</Tag> : <Tag>Inactive</Tag>;
}

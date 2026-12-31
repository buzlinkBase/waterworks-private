import { Checkbox } from "antd";

/** The papers on the location's list, and any already ticked that has since left it. */
export function DocumentChecks({ asked, value, onChange }: { asked: string[]; value: string[]; onChange: (documents: string[]) => void }) {
  const options = [...asked, ...value.filter((d) => !asked.includes(d))];
  return <Checkbox.Group className="flex flex-col gap-1" value={value} options={options} onChange={(v) => onChange(v as string[])} />;
}

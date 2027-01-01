import { Input, InputNumber } from "antd";
import { DeleteOutlined, PlusOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import type { ChargeDraft } from "../utils/charge-draft";

const MAX_LINES = 20;

/** Charges added by hand on top of the standard fee: materials, a road-cutting permit. */
export function ChargeLines({ value, onChange }: { value: ChargeDraft[]; onChange: (lines: ChargeDraft[]) => void }) {
  const change = (index: number, part: Partial<ChargeDraft>) => onChange(value.map((line, i) => (i === index ? { ...line, ...part } : line)));
  return (
    <div className="flex flex-col gap-2">
      {value.map((line, i) => (
        <div key={i} className="flex items-center gap-2">
          <Input className="flex-1" aria-label="What it is for" placeholder="Pipes and fittings" maxLength={200} value={line.description} onChange={(e) => change(i, { description: e.target.value })} />
          <InputNumber className="w-32!" aria-label="Amount" placeholder="Amount" min={0} precision={2} value={line.amount} onChange={(amount) => change(i, { amount })} />
          <IconAction title="Remove" icon={<DeleteOutlined />} danger onClick={() => onChange(value.filter((_, at) => at !== i))} />
        </div>
      ))}
      {value.length < MAX_LINES && <Button className="self-start" icon={<PlusOutlined />} onClick={() => onChange([...value, { description: "", amount: null }])}>Add a charge</Button>}
    </div>
  );
}

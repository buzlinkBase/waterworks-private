import { AutoComplete, Input, InputNumber, Select } from "antd";
import { DeleteOutlined, PlusOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { WithAdd } from "@/shared/components/with-add";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney, formatReading } from "@/shared/utils/format";
import { LINE_LABEL } from "../constants/label.const";
import { useCrews, useMaterials } from "../hooks/use-maintenance-queries";
import type { LineKind, Material } from "../models/maintenance.model";
import { AddMaterial } from "./add-maintenance";
import { lineCost, totalOf, type LineDraft } from "../utils/job-rules";

let made = 0;
const blank = (kind: LineKind, part: Partial<LineDraft> = {}): LineDraft => ({
  key: `new-${++made}`, id: null, kind, materialId: null, workerUserId: null, description: "", unit: kind === "Labor" ? "hour" : "", unitCost: null, planned: 0, quantity: null, ...part,
});

interface Props {
  value: LineDraft[];
  onChange: (lines: LineDraft[]) => void;
  /** What the crew used is recorded, beside the plan. Otherwise the plan itself is written. */
  used?: boolean;
  /** The crew whose people and rates are offered for labor. */
  crewId?: string | null;
}

/** Materials, labor and other costs. A planned line keeps its item and price once work started; another price is another line. */
export function JobLinesEditor({ value, onChange, used = false, crewId }: Props) {
  const currency = useCurrency();
  const { data: materials } = useMaterials();
  const { data: crews } = useCrews();
  const change = (key: string, part: Partial<LineDraft>) => onChange(value.map((l) => (l.key === key ? { ...l, ...part } : l)));
  const crew = crews?.find((c) => c.id === crewId);
  const workers = (crew ? [crew] : (crews ?? [])).flatMap((c) => c.members).filter((m, i, all) => m.name && !m.hasLeft && all.findIndex((x) => x.name === m.name) === i);
  const missing = crew?.members.filter((m) => m.name && !m.hasLeft && !value.some((l) => l.kind === "Labor" && l.description === m.name)) ?? [];

  const take = (key: string, m: Material) => change(key, { materialId: m.id, description: m.name, unit: m.unit, unitCost: m.unitCost });

  const item = (l: LineDraft) => {
    if (l.id && used) return <span>{l.description}</span>;
    if (l.kind === "Material")
      return <WithAdd add={<AddMaterial onCreated={(m) => take(l.key, m)} />}><Select className="w-full" showSearch optionFilterProp="label" placeholder="Choose the material" value={l.materialId ?? undefined}
        options={(materials ?? []).filter((m) => m.isActive || m.id === l.materialId).map((m) => ({ value: m.id, label: `${m.name} (${m.code})` }))}
        onChange={(id: string) => take(l.key, materials!.find((x) => x.id === id)!)} /></WithAdd>;
    if (l.kind === "Labor")
      return <AutoComplete className="w-full" placeholder="Who works" value={l.description} options={workers.map((w) => ({ value: w.name! }))}
        onChange={(name: string) => {
          const who = workers.find((w) => w.name === name);
          change(l.key, who ? { description: name, workerUserId: who.userId, unitCost: who.hourlyRate } : { description: name, workerUserId: null });
        }} />;
    return <Input maxLength={200} placeholder="Equipment rental, permit, road repair" value={l.description} onChange={(e) => change(l.key, { description: e.target.value })} />;
  };

  return (
    <div className="flex flex-col gap-2">
      {value.map((l) => {
        const fixed = !!l.id && used;
        return (
          <div key={l.key} className="grid grid-cols-2 items-center gap-2 border-0 border-b border-solid border-(--ant-color-border-secondary) pb-2 md:grid-cols-[6rem_1fr_7rem_8rem_7rem_2rem]">
            <span className="text-gray-500">{LINE_LABEL[l.kind]}</span>
            <div className="order-first col-span-2 min-w-0 md:order-none md:col-span-1">{item(l)}</div>
            <InputNumber aria-label={l.kind === "Labor" ? "Hours" : "Quantity"} className="w-full!" min={0} precision={3} placeholder={l.kind === "Labor" ? "Hours" : "Quantity"} suffix={l.unit || undefined} value={l.quantity} onChange={(quantity) => change(l.key, { quantity })} />
            {fixed ? <span className="text-right">{formatMoney(l.unitCost, currency)}</span>
              : <InputNumber aria-label="Cost each" className="w-full!" min={0} precision={2} placeholder="Cost each" value={l.unitCost} onChange={(unitCost) => change(l.key, { unitCost })} />}
            <span className="text-right tabular-nums">{formatMoney(lineCost(l.unitCost, l.quantity), currency)}{used && l.planned > 0 && <span className="block text-xs text-gray-500">planned {formatReading(l.planned)}</span>}</span>
            <span className="text-right">{!(fixed && l.planned > 0) && <IconAction title="Remove" icon={<DeleteOutlined />} danger onClick={() => onChange(value.filter((x) => x.key !== l.key))} />}</span>
          </div>
        );
      })}
      <div className="flex flex-wrap items-center gap-2">
        <Button size="small" icon={<PlusOutlined />} onClick={() => onChange([...value, blank("Material")])}>Material</Button>
        <Button size="small" icon={<PlusOutlined />} onClick={() => onChange([...value, blank("Labor")])}>Labor</Button>
        <Button size="small" icon={<PlusOutlined />} onClick={() => onChange([...value, blank("Other")])}>Other cost</Button>
        {missing.length > 0 && <Button size="small" type="link" onClick={() => onChange([...value, ...missing.map((m) => blank("Labor", { description: m.name!, workerUserId: m.userId, unitCost: m.hourlyRate }))])}>Add everyone in {crew!.name}</Button>}
        <strong className="ml-auto tabular-nums">{used ? "Used" : "Estimate"}: {formatMoney(totalOf(value), currency)}</strong>
      </div>
    </div>
  );
}

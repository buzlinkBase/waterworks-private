import { Select } from "antd";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { OfferAdd, WithAdd } from "@/shared/components/with-add";
import type { Preset } from "../models/charge.model";

interface Props<T> {
  presets: Preset<T>[] | undefined;
  onPick: (values: T) => void;
  /** Opens the form for a new preset; "Add new" is offered only when this is given and the person may edit presets. */
  onAdd?: () => void;
  /** What the add action says, e.g. "Add a surcharge preset". */
  addLabel?: string;
}

/** "Start from a preset": fills the form; nothing is saved until the user saves. Its add action puts a preset on the list. */
export function PresetPicker<T>({ presets, onPick, onAdd, addLabel = "Add a preset" }: Props<T>) {
  const empty = !presets?.length;
  if (empty && !onAdd) return null;
  return (
    <div className="mb-4 flex items-center gap-2">
      <div className="min-w-0 flex-1">
        <WithAdd add={onAdd && <PermissionGate permission="waterworks:Location Settings:Edit"><OfferAdd label={addLabel} open={onAdd} /></PermissionGate>}>
          <Select placeholder={empty ? "No presets yet" : "Start from a preset (optional)"} allowClear value={undefined} disabled={empty && !onAdd}
            options={(presets ?? []).map((p) => ({ value: p.id, label: <span><strong>{p.title}</strong> <span className="text-gray-500">{p.description}</span></span> }))}
            onChange={(key: string) => { const p = presets?.find((x) => x.id === key); if (p) onPick(p.values); }} />
        </WithAdd>
      </div>
    </div>
  );
}

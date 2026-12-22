import { Select } from "antd";
import { PlusOutlined } from "@ant-design/icons";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import type { Preset } from "../models/charge.model";

interface Props<T> {
  presets: Preset<T>[] | undefined;
  onPick: (values: T) => void;
  /** Opens the form for a new preset; the "+" is shown only when this is given and the person may edit presets. */
  onAdd?: () => void;
  /** What the "+" says, e.g. "Add a surcharge preset". */
  addLabel?: string;
}

/** "Start from a preset": fills the form; nothing is saved until the user saves. The "+" adds a preset to the list. */
export function PresetPicker<T>({ presets, onPick, onAdd, addLabel = "Add a preset" }: Props<T>) {
  const empty = !presets?.length;
  if (empty && !onAdd) return null;
  return (
    <div className="mb-4 flex items-center gap-2">
      <Select className="min-w-0 flex-1" placeholder={empty ? "No presets yet. Add one with +" : "Start from a preset (optional)"} allowClear value={undefined} disabled={empty}
        options={(presets ?? []).map((p) => ({ value: p.id, label: <span><strong>{p.title}</strong> <span className="text-gray-500">{p.description}</span></span> }))}
        onChange={(key) => { const p = presets?.find((x) => x.id === key); if (p) onPick(p.values); }} />
      {onAdd && (
        <PermissionGate permission="waterworks:Location Settings:Edit">
          <IconAction title={addLabel} icon={<PlusOutlined />} write onClick={onAdd} />
        </PermissionGate>
      )}
    </div>
  );
}

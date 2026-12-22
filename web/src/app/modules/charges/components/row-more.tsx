import { Dropdown, message } from "antd";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { EllipsisOutlined } from "@ant-design/icons";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { useSavePreset } from "../hooks/use-charge-queries";
import type { ChargeKind, DiscountTypeRequest, PenaltyRequest, SurchargeRequest } from "../models/charge.model";
import { errorText } from "./step-modal";

const PRESET_PERMISSION = "waterworks:Location Settings:Edit";

interface Props {
  /** The permission that lets someone clone this kind of charge. */
  clonePermission: string;
  onClone: () => void;
  cloning?: boolean;
  /** What "Save as preset" stores: the charge as its form takes it. */
  preset: { kind: ChargeKind; title: string; description: string; values: PenaltyRequest | DiscountTypeRequest | SurchargeRequest };
}

/** The less-used actions of a charge row: copy it, or keep it as a preset to start the next one from. */
export function RowMore({ clonePermission, onClone, cloning, preset }: Props) {
  const canClone = useHasPermission(clonePermission);
  const canPreset = useHasPermission(PRESET_PERMISSION);
  const save = useSavePreset();
  if (!canClone && !canPreset) return null;

  const saveAsPreset = async () => {
    try {
      await save.mutateAsync({ body: { ...preset, description: preset.description.slice(0, 300), sortOrder: 0 } });
      void message.success(`Saved "${preset.title}" as a preset.`);
    } catch (e) {
      void message.error(errorText(e) ?? "It couldn't be saved as a preset.");
    }
  };

  return (
    <Dropdown trigger={["click"]} menu={{
      items: [
        canClone && { key: "clone", label: "Clone", onClick: onClone },
        canPreset && { key: "preset", label: "Save as preset", onClick: () => void saveAsPreset() },
      ].filter(Boolean) as { key: string; label: string; onClick: () => void }[],
    }}>
      <span className="inline-flex"><IconAction title="More" icon={<EllipsisOutlined />} write loading={cloning || save.isPending} /></span>
    </Dropdown>
  );
}

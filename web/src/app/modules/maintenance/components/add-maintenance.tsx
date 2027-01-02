import { AddButton } from "@/shared/components/with-add";
import { MAINTENANCE_MANAGE } from "../constants/permission.const";
import { useProblemTypes } from "../hooks/use-maintenance-queries";
import type { Material } from "../models/maintenance.model";
import { AssetFormModal } from "./asset-form-modal";
import { CrewModal } from "./crew-tab";
import { MaterialModal } from "./material-tab";
import { nextSortOrder, ProblemTypeModal } from "./problem-type-tab";

interface Props { onCreated: (id: string) => void }

/** The add actions of the maintenance selects, with the same dialogs as Master data: add one here, then it is chosen. */
export function AddCrew({ onCreated }: Props) {
  return <AddButton permission={MAINTENANCE_MANAGE} label="Add a crew" dialog={({ open, close }) => <CrewModal editing={open ? "new" : null} onClose={close} onSaved={(c) => onCreated(c.id)} />} />;
}

export function AddProblemType({ onCreated }: Props) {
  const { data } = useProblemTypes();
  return <AddButton permission={MAINTENANCE_MANAGE} label="Add a problem type" dialog={({ open, close }) => <ProblemTypeModal editing={open ? "new" : null} nextOrder={nextSortOrder(data)} onClose={close} onSaved={(t) => onCreated(t.id)} />} />;
}

export function AddAsset({ onCreated }: Props) {
  return <AddButton permission={MAINTENANCE_MANAGE} label="Add an asset" dialog={({ open, close }) => <AssetFormModal open={open} editing={null} onClose={close} onSaved={(a) => onCreated(a.id)} />} />;
}

/** Gives the whole material: a cost line also takes its unit and price. */
export function AddMaterial({ onCreated }: { onCreated: (material: Material) => void }) {
  return <AddButton permission={MAINTENANCE_MANAGE} label="Add a material" dialog={({ open, close }) => <MaterialModal editing={open ? "new" : null} onClose={close} onSaved={onCreated} />} />;
}

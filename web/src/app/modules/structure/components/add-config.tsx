import { useMemo } from "react";
import { z } from "zod";
import { EditModal } from "@/shared/components/edit-modal";
import { SelectField, TextField } from "@/shared/components/form-fields";
import { AddButton } from "@/shared/components/with-add";
import { useBarangays, useSaveBarangay, useSaveRoute, useSaveZone, useZones } from "../hooks/use-structure-queries";

const PERMISSION = "waterworks:Structure:Create";
const code = z.string().trim().min(1, "Code is required").max(16, "At most 16 characters");
const name = z.string().trim().min(1, "Name is required").max(100, "At most 100 characters");
const idOf = (created: unknown) => (created as { id?: string } | undefined)?.id;

const barangaySchema = z.object({ code, name });
type BarangayForm = z.infer<typeof barangaySchema>;
const BLANK_BARANGAY: BarangayForm = { code: "", name: "" };

/** The add action of a barangay select. */
export function AddBarangay({ onCreated }: { onCreated?: (id: string) => void }) {
  const save = useSaveBarangay();
  return (
    <AddButton permission={PERMISSION} label="Add a barangay"
      dialog={({ open, close }) => (
        <EditModal<BarangayForm> open={open} title="Add barangay" schema={barangaySchema} initial={BLANK_BARANGAY} saving={save.isPending} onClose={close}
          onSave={async (values) => {
            const id = idOf(await save.mutateAsync({ id: null, body: { ...values, isActive: true } }));
            if (id) onCreated?.(id);
            close();
          }}>
          {(control) => (
            <>
              <TextField control={control} name="code" label="Code" required maxLength={16} />
              <TextField control={control} name="name" label="Name" required maxLength={100} />
            </>
          )}
        </EditModal>
      )} />
  );
}

const zoneSchema = z.object({ barangayId: z.string({ error: "Choose the barangay" }).min(1, "Choose the barangay"), code, name });
type ZoneForm = z.infer<typeof zoneSchema>;

/** The add action of a zone select. Starts on the barangay already chosen. */
export function AddZone({ barangayId, onCreated }: { barangayId?: string; onCreated?: (id: string, barangayId: string) => void }) {
  const { data: barangays } = useBarangays();
  const save = useSaveZone();
  const options = useMemo(() => (barangays ?? []).filter((b) => b.isActive).map((b) => ({ value: b.id, label: b.name })), [barangays]);
  const initial = useMemo<ZoneForm>(() => ({ barangayId: barangayId ?? "", code: "", name: "" }), [barangayId]);
  return (
    <AddButton permission={PERMISSION} label="Add a zone"
      dialog={({ open, close }) => (
        <EditModal<ZoneForm> open={open} title="Add zone" schema={zoneSchema} initial={initial} saving={save.isPending} onClose={close}
          onSave={async (values) => {
            const id = idOf(await save.mutateAsync({ id: null, body: { ...values, isActive: true } }));
            if (id) onCreated?.(id, values.barangayId);
            close();
          }}>
          {(control) => (
            <>
              <SelectField control={control} name="barangayId" label="Barangay" required options={options} placeholder="Choose the barangay"
                renderAdd={(choose) => <AddBarangay onCreated={choose} />} />
              <TextField control={control} name="code" label="Code" required maxLength={16} />
              <TextField control={control} name="name" label="Name" required maxLength={100} />
            </>
          )}
        </EditModal>
      )} />
  );
}

const routeSchema = z.object({ zoneId: z.string({ error: "Choose the zone" }).min(1, "Choose the zone"), code, name });
type RouteForm = z.infer<typeof routeSchema>;

/** The add action of a route select. Starts on the zone already chosen. */
export function AddRoute({ zoneId, onCreated }: { zoneId?: string; onCreated?: (id: string, zoneId: string) => void }) {
  const { data: zones } = useZones();
  const save = useSaveRoute();
  const options = useMemo(() => (zones ?? []).filter((z) => z.isActive).map((z) => ({ value: z.id, label: `${z.name} · ${z.barangayName}` })), [zones]);
  const initial = useMemo<RouteForm>(() => ({ zoneId: zoneId ?? "", code: "", name: "" }), [zoneId]);
  return (
    <AddButton permission={PERMISSION} label="Add a route"
      dialog={({ open, close }) => (
        <EditModal<RouteForm> open={open} title="Add route" schema={routeSchema} initial={initial} saving={save.isPending} onClose={close}
          onSave={async (values) => {
            const id = idOf(await save.mutateAsync({ id: null, body: { ...values, isActive: true } }));
            if (id) onCreated?.(id, values.zoneId);
            close();
          }}>
          {(control) => (
            <>
              <SelectField control={control} name="zoneId" label="Zone" required options={options} placeholder="Choose the zone"
                renderAdd={(choose) => <AddZone onCreated={choose} />} />
              <TextField control={control} name="code" label="Code" required maxLength={16} />
              <TextField control={control} name="name" label="Name" required maxLength={100} />
            </>
          )}
        </EditModal>
      )} />
  );
}

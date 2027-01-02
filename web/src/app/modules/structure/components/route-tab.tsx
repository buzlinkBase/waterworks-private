import { useMemo, useState } from "react";
import { Button, Select } from "antd";
import { EditOutlined, OrderedListOutlined, PlusOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import { z } from "zod";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { ActiveTag } from "@/shared/components/active-tag";
import { EditModal } from "@/shared/components/edit-modal";
import { NumberField, SelectField, SwitchField, TextField } from "@/shared/components/form-fields";
import { useRoutes, useSaveRoute, useZones } from "../hooks/use-structure-queries";
import { AddZone } from "./add-config";
import type { RouteDto } from "../models/structure.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const schema = z.object({
  zoneId: z.string({ error: "Choose the zone" }).min(1, "Choose the zone"),
  code: z.string().trim().min(1, "Code is required").max(16, "At most 16 characters"),
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
  isActive: z.boolean(),
  sortOrder: z.number().int().min(1, "At least 1").max(100_000, "At most 100,000").nullable(),
});
type Form = z.infer<typeof schema>;

export function RouteTab() {
  const navigate = useNavigate();
  const [zoneFilter, setZoneFilter] = useState<string | undefined>();
  const { data: zones } = useZones();
  const { data, isLoading } = useRoutes(zoneFilter);
  const save = useSaveRoute();
  const [editing, setEditing] = useState<RouteDto | "new" | null>(null);
  const label = (z: { barangayName: string; name: string }) => `${z.name} · ${z.barangayName}`;
  const options = useMemo(() => (zones ?? []).filter((z) => z.isActive || (editing && editing !== "new" && editing.zoneId === z.id)).map((z) => ({ value: z.id, label: label(z) })), [zones, editing]);
  const initial: Form = editing && editing !== "new"
    ? { zoneId: editing.zoneId, code: editing.code, name: editing.name, isActive: editing.isActive, sortOrder: editing.sortOrder }
    : { zoneId: zoneFilter ?? "", code: "", name: "", isActive: true, sortOrder: null };

  return (
    <>
      <div className="mb-3 flex flex-wrap items-center justify-between gap-2">
        <Select
          allowClear showSearch optionFilterProp="label" placeholder="All zones" className="w-72"
          value={zoneFilter} onChange={setZoneFilter}
          options={(zones ?? []).map((z) => ({ value: z.id, label: label(z) }))}
        />
        <PermissionGate permission="waterworks:Structure:Create">
          <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add route</Button>
        </PermissionGate>
      </div>
      <FitTable<RouteDto>
        rowKey="id" size="middle" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 25, hideOnSinglePage: true }}
        locale={{ emptyText: "No routes yet. A route is where a meter reader walks; add one under a zone." }}
        columns={[
          { title: "Barangay", dataIndex: "barangayName" },
          { title: "Zone", dataIndex: "zoneName" },
          { title: "Code", dataIndex: "code", width: 120 },
          { title: "Route", dataIndex: "name" },
          { title: "Consumers", dataIndex: "consumerCount", width: 110, align: "right" },
          { title: "Order", dataIndex: "sortOrder", width: 80, align: "right" },
          { title: "Status", dataIndex: "isActive", width: 120, render: (v: boolean) => <ActiveTag active={v} /> },
          {
            title: "", key: "edit", width: 88,
            render: (_, row) => (
              <div className="flex justify-end">
                <PermissionGate permission="waterworks:Consumer:Edit">
                  <IconAction title="Arrange consumers" icon={<OrderedListOutlined />} write onClick={() => void navigate({ to: "/structure/routes/$id/arrange", params: { id: row.id } })} />
                </PermissionGate>
                <PermissionGate permission="waterworks:Structure:Edit">
                  <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(row)} />
                </PermissionGate>
              </div>
            ),
          },
        ]}
      />
      <EditModal<Form>
        open={editing !== null}
        title={editing === "new" ? "Add route" : "Edit route"}
        schema={schema}
        initial={initial}
        saving={save.isPending}
        onClose={() => setEditing(null)}
        onSave={async (values) => {
          await save.mutateAsync({ id: editing && editing !== "new" ? editing.id : null, body: values });
          setEditing(null);
        }}
      >
        {(control) => (
          <>
            <SelectField control={control} name="zoneId" label="Zone" required options={options} placeholder="Choose the zone"
              renderAdd={(choose) => <AddZone onCreated={choose} />} />
            <TextField control={control} name="code" label="Code" required maxLength={16} />
            <TextField control={control} name="name" label="Name" required maxLength={100} />
            <NumberField control={control} name="sortOrder" label="Order" min={1} max={100000} precision={0} placeholder="Last"
              hint="Its place among the routes of the zone, in lists and printed bills. Leave gaps (10, 20, 30) to put one in between later." />
            <SwitchField control={control} name="isActive" label="Status" />
          </>
        )}
      </EditModal>
    </>
  );
}

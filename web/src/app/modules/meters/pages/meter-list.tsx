import { useMemo, useState } from "react";
import { Button, Card, Input, Select, Tag } from "antd";
import { PlusOutlined } from "@ant-design/icons";
import { Link } from "@tanstack/react-router";
import { z } from "zod";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { EditModal } from "@/shared/components/edit-modal";
import { PageHeader } from "@/shared/components/page-header";
import { SelectField, TextField } from "@/shared/components/form-fields";
import { useMeterBrands } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { useMeters, useSaveMeter } from "../hooks/use-meter-queries";
import type { MeterListItem, MeterQuery, MeterState } from "../models/meter.model";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const STATE_COLOR: Record<MeterState, string> = { InStock: "blue", Installed: "green", Removed: "default", Defective: "red" };
const STATE_LABEL: Record<MeterState, string> = { InStock: "In stock", Installed: "Installed", Removed: "Removed", Defective: "Faulty" };

const schema = z.object({
  meterNo: z.string().trim().min(1, "Meter number is required").max(50, "At most 50 characters"),
  brandId: z.string().nullable().optional(),
  size: z.string().trim().max(16, "At most 16 characters").nullable().optional(),
  remarks: z.string().trim().max(500, "At most 500 characters").nullable().optional(),
});
type Form = z.infer<typeof schema>;

export default function MeterList() {
  const [query, setQuery] = useState<MeterQuery>({ page: 1, pageSize: 25 });
  const { data, isLoading, isFetching } = useMeters(query);
  const { data: brands } = useMeterBrands();
  const save = useSaveMeter();
  const [editing, setEditing] = useState<MeterListItem | "new" | null>(null);
  const brandOptions = useMemo(
    () => (brands ?? []).filter((b) => b.isActive || (editing && editing !== "new" && editing.brandId === b.id)).map((b) => ({ value: b.id, label: b.name })),
    [brands, editing],
  );
  const initial: Form = editing && editing !== "new"
    ? { meterNo: editing.meterNo, brandId: editing.brandId, size: editing.size, remarks: editing.remarks }
    : { meterNo: "", brandId: null, size: null, remarks: null };

  return (
    <>
      <PageHeader
        title="Meters"
        subtitle="The meter stock and where each meter is. A meter goes on a consumer from that consumer's page."
        actions={
          <PermissionGate permission="waterworks:Meter:Create">
            <Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add meter</Button>
          </PermissionGate>
        }
      />
      <Card>
        <div className="mb-4 flex flex-wrap gap-2">
          <Input.Search allowClear className="w-72" placeholder="Meter no., consumer or account"
            onSearch={(value) => setQuery((q) => ({ ...q, search: value || undefined, page: 1 }))} />
          <Select allowClear placeholder="Status" className="w-40" value={query.state}
            onChange={(v: MeterState | undefined) => setQuery((q) => ({ ...q, state: v, page: 1 }))}
            options={(Object.keys(STATE_LABEL) as MeterState[]).map((s) => ({ value: s, label: STATE_LABEL[s] }))} />
        </div>
        <FitTable<MeterListItem>
          rowKey="id" size="middle" loading={isLoading || isFetching} dataSource={data?.items ?? []}
          locale={{ emptyText: "No meters yet. Add the meters you have, or import consumers with their meter numbers." }}
          pagination={{
            current: data?.page ?? 1, pageSize: data?.pageSize ?? 25, total: data?.total ?? 0, showSizeChanger: false,
            showTotal: (total) => `${total.toLocaleString()} meters`,
            onChange: (page) => setQuery((q) => ({ ...q, page })),
          }}
          columns={[
            { title: "Meter no.", dataIndex: "meterNo", width: 150 },
            { title: "Brand", dataIndex: "brandName", render: (v: string | null) => v ?? "—" },
            { title: "Size", dataIndex: "size", width: 90, render: (v: string | null) => v ?? "—" },
            { title: "Status", dataIndex: "state", width: 120, render: (v: MeterState) => <Tag color={STATE_COLOR[v]}>{STATE_LABEL[v]}</Tag> },
            {
              title: "On consumer", key: "consumer",
              render: (_, row) => row.consumerId
                ? <Link to="/consumers/$id" params={{ id: row.consumerId }}>{row.consumerName} · {row.consumerAccountNo}</Link>
                : "—",
            },
            {
              title: "", key: "edit", width: 90,
              render: (_, row) => (
                <PermissionGate permission="waterworks:Meter:Edit">
                  <Button type="link" onClick={() => setEditing(row)}>Edit</Button>
                </PermissionGate>
              ),
            },
          ]}
        />
      </Card>
      <EditModal<Form>
        open={editing !== null} title={editing === "new" ? "Add meter" : "Edit meter"}
        schema={schema} initial={initial} saving={save.isPending}
        onClose={() => setEditing(null)}
        onSave={async (values) => {
          await save.mutateAsync({
            id: editing && editing !== "new" ? editing.id : null,
            body: { meterNo: values.meterNo, brandId: values.brandId || null, size: values.size || null, remarks: values.remarks || null },
          });
          setEditing(null);
        }}
      >
        {(control) => (
          <>
            <TextField control={control} name="meterNo" label="Meter number" required maxLength={50} />
            <SelectField control={control} name="brandId" label="Brand" options={brandOptions} allowClear placeholder="Choose" />
            <TextField control={control} name="size" label="Size" maxLength={16} placeholder='e.g. 1/2"' />
            <TextField control={control} name="remarks" label="Remarks" maxLength={500} />
          </>
        )}
      </EditModal>
    </>
  );
}

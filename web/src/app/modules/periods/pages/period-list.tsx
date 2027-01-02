import { useMemo, useState } from "react";
import { Card, Tag } from "antd";
import { DeleteOutlined, LockOutlined, PlusOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import { z } from "zod";
import { Button } from "@onepunch/ui/components/button/button";
import { ConfirmAction } from "@onepunch/ui/components/confirm-action/confirm-action";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { EditModal } from "@/shared/components/edit-modal";
import { CheckboxField, NumberField, SelectField } from "@/shared/components/form-fields";
import { PageHeader } from "@/shared/components/page-header";
import { useCreatePeriod, usePeriods, useRemovePeriod } from "../hooks/use-period-queries";
import type { PeriodListItem } from "../models/period.model";
import { MONTHS, nextPeriod } from "../utils/schedule-form";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const schema = z.object({
  year: z.number({ error: "Enter the year" }).int().min(2000, "Enter a year").max(2100, "Enter a year"),
  month: z.number({ error: "Choose the month" }).int().min(1).max(12),
  copySchedules: z.boolean(),
});
type Form = z.infer<typeof schema>;

export default function PeriodList() {
  const navigate = useNavigate();
  const { data, isLoading } = usePeriods();
  const create = useCreatePeriod();
  const remove = useRemovePeriod();
  const [adding, setAdding] = useState(false);
  const initial = useMemo<Form>(() => ({ ...nextPeriod(data?.[0]), copySchedules: true }), [data]);
  const canCopy = (data ?? []).some((p) => p.scheduledZones > 0);

  return (
    <>
      <PageHeader
        title="Billing periods"
        subtitle="One per month. Each zone has its own calendar inside it: when it is read, billed, due, penalised and cut."
        actions={
          <PermissionGate permission="waterworks:Billing Schedule:Create">
            <Button type="primary" icon={<PlusOutlined />} onClick={() => setAdding(true)}>New period</Button>
          </PermissionGate>
        }
      />
      <Card>
        <FitTable<PeriodListItem>
          rowKey="id" loading={isLoading} dataSource={data ?? []} pagination={{ pageSize: 24, hideOnSinglePage: true }}
          locale={{ emptyText: "No billing periods yet. Add the month you are about to read." }}
          onRow={(row) => ({ onClick: () => navigate({ to: "/periods/$id", params: { id: row.id } }), className: "cursor-pointer" })}
          columns={[
            { title: "Period", dataIndex: "name" },
            {
              title: "Zones scheduled", key: "zones",
              render: (_, row) => {
                const all = row.activeZones > 0 && row.scheduledZones >= row.activeZones;
                return <Tag color={all ? "green" : row.scheduledZones === 0 ? "default" : "orange"}>{row.scheduledZones} of {row.activeZones}</Tag>;
              },
            },
            { title: "Status", dataIndex: "isLocked", render: (v: boolean) => (v ? <Tag icon={<LockOutlined />}>Locked</Tag> : <Tag color="blue">Open</Tag>) },
            {
              title: "", key: "x", width: 56,
              render: (_, row) => row.canRemove && (
                <PermissionGate permission="waterworks:Billing Schedule:Delete">
                  {/* The row opens the month when clicked; the button and its confirmation must not.
                      The inner span is what the confirmation opens beside: IconAction passes no ref on. */}
                  <span onClick={(e) => e.stopPropagation()}>
                    <ConfirmAction verb="Remove" subject="billing period" name={row.name} onConfirm={() => remove.mutate(row.id)}
                      consequence={row.scheduledZones > 0 ? "Its zones' dates are removed too." : undefined}>
                      <span><IconAction title="Remove" icon={<DeleteOutlined />} danger write loading={remove.isPending && remove.variables === row.id} /></span>
                    </ConfirmAction>
                  </span>
                </PermissionGate>
              ),
            },
          ]}
        />
      </Card>
      <EditModal<Form>
        open={adding} title="New billing period" schema={schema} initial={initial} saving={create.isPending} okText="Add"
        onClose={() => setAdding(false)}
        onSave={async (values) => {
          const created = await create.mutateAsync(values);
          setAdding(false);
          await navigate({ to: "/periods/$id", params: { id: created.id } });
        }}
      >
        {(control) => (
          <>
            <SelectField control={control} name="month" label="Month" required options={MONTHS.map((m, i) => ({ value: i + 1, label: m }))} />
            <NumberField control={control} name="year" label="Year" required min={2000} max={2100} precision={0} />
            {canCopy && (
              <CheckboxField control={control} name="copySchedules" text="Copy each zone's dates and reader from its last schedule"
                hint="The dates move to the new month. You can change any of them after." />
            )}
          </>
        )}
      </EditModal>
    </>
  );
}

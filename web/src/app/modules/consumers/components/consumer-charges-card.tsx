import { useMemo, useState } from "react";
import { Card, Table, Tag, message } from "antd";
import { EditOutlined, PlusOutlined, PoweroffOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { z } from "zod";
import { Button } from "@onepunch/ui/components/button/button";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { EditModal } from "@/shared/components/edit-modal";
import { DateField, NumberField, TextAreaField, TextField } from "@/shared/components/form-fields";
import { RowActions } from "@/shared/components/row-actions";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import { errorText } from "@/app/modules/charges/components/step-modal";
import { useConsumerCharges, useSaveConsumerCharge, useSetConsumerChargeActive } from "../hooks/use-consumer-charge-queries";
import type { ConsumerCharge } from "../models/consumer-charge.model";

const schema = z.object({
  name: z.string().trim().min(1, "Say what it is for").max(100, "At most 100 characters"),
  amount: z.number({ error: "Enter the amount of each bill" }).positive("More than 0").max(10_000_000),
  bills: z.number({ error: "Enter a number" }).int("Whole number").min(1, "At least 1").max(120, "At most 120").nullable(),
  startDate: z.string({ error: "Choose the first day" }).min(1, "Choose the first day"),
  notes: z.string().trim().max(500, "At most 500 characters").nullable().optional(),
});
type Form = z.infer<typeof schema>;

/** Installments and other charges set for this consumer. Each is added to the bills made from its start date, a set number of times. */
export function ConsumerChargesCard({ consumerId }: { consumerId: string }) {
  const currency = useCurrency();
  const { data, isLoading } = useConsumerCharges(consumerId);
  const save = useSaveConsumerCharge();
  const setActive = useSetConsumerChargeActive();
  const [editing, setEditing] = useState<ConsumerCharge | "new" | null>(null);

  const initial = useMemo<Form>(() => editing && editing !== "new"
    ? { name: editing.name, amount: editing.amount, bills: editing.bills, startDate: editing.startDate, notes: editing.notes }
    : { name: "", amount: 0, bills: 6, startDate: dayjs().format("YYYY-MM-DD"), notes: null }, [editing]);
  const locked = editing !== null && editing !== "new" && editing.billed > 0;

  const toggle = async (row: ConsumerCharge) => {
    try { await setActive.mutateAsync({ id: row.id, isActive: !row.isActive }); }
    catch (e) { void message.error(errorText(e) ?? "It couldn't be changed."); }
  };

  return (
    <Card title="Installments and other charges"
      extra={<PermissionGate permission="waterworks:Consumer:Edit"><Button icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add a charge</Button></PermissionGate>}>
      <Table<ConsumerCharge>
        rowKey="id" size="small" pagination={false} loading={isLoading} dataSource={data ?? []}
        locale={{ emptyText: "None. Add an installment, a promissory note or any charge that only this consumer pays." }}
        columns={[
          { title: "For", dataIndex: "name" },
          { title: "Each bill", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
          { title: "Billed", key: "billed", render: (_, r) => (r.bills === null ? `${r.billed} so far` : `${r.billed} of ${r.bills}`) },
          { title: "Starts", dataIndex: "startDate", render: formatDate },
          { title: "Status", key: "status", render: (_, r) => (!r.isActive ? <Tag>Stopped</Tag> : r.bills !== null && r.billed >= r.bills ? <Tag color="green">Paid off</Tag> : <Tag color="blue">Running</Tag>) },
          {
            title: "", key: "a", width: 90,
            render: (_, r) => (
              <PermissionGate permission="waterworks:Consumer:Edit">
                <RowActions>
                  <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(r)} />
                  <IconAction title={r.isActive ? "Stop billing it" : "Bill it again"} icon={<PoweroffOutlined />} write loading={setActive.isPending && setActive.variables?.id === r.id} onClick={() => void toggle(r)} />
                </RowActions>
              </PermissionGate>
            ),
          },
        ]}
      />
      <EditModal<Form>
        open={editing !== null} title={editing === "new" ? "Add a charge" : "Change the charge"} schema={schema} initial={initial} saving={save.isPending}
        onClose={() => setEditing(null)}
        onSave={async (v) => {
          try {
            await save.mutateAsync({ id: editing && editing !== "new" ? editing.id : null, body: { consumerId, name: v.name, amount: v.amount, bills: v.bills, startDate: v.startDate, notes: v.notes || null } });
            setEditing(null);
          } catch (e) { void message.error(errorText(e) ?? "It couldn't be saved."); }
        }}
      >
        {(control) => (
          <>
            <TextField control={control} name="name" label="What it is for" required maxLength={100} placeholder="Installment: connection fee" />
            <NumberField control={control} name="amount" label="Added to each bill" required min={0} precision={2} />
            <NumberField control={control} name="bills" label="Number of bills" min={1} max={120} precision={0} hint="Empty: every bill until you stop it." />
            <DateField control={control} name="startDate" label="From the bill dated" required disabled={locked} />
            <TextAreaField control={control} name="notes" label="Notes" rows={2} maxLength={500} />
            {locked && <p className="text-xs text-gray-500">Bills have already carried this charge, so its amount and start date can't change. Stop it and add a new one.</p>}
          </>
        )}
      </EditModal>
    </Card>
  );
}

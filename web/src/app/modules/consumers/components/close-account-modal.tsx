import { useMemo } from "react";
import { Alert, Descriptions, Spin } from "antd";
import { z } from "zod";
import { EditModal } from "@/shared/components/edit-modal";
import { DateField, NumberField, SwitchField, TextAreaField } from "@/shared/components/form-fields";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useCloseAccount, useClosurePreview } from "../hooks/use-consumer-queries";

const schema = z.object({
  reason: z.string().trim().min(1, "Say why the account is closing").max(300, "At most 300 characters"),
  closedOn: z.string({ error: "Choose the date" }).min(1, "Choose the date"),
  finalReading: z.number().min(0, "Can't be negative").nullable().optional(),
  defective: z.boolean(),
});
type Form = z.infer<typeof schema>;

interface Props { open: boolean; consumerId: string; onClose: () => void }

/** Closing an account: what is owed, the deposit applied to it, what is refunded, and the meter taken out. */
export function CloseAccountModal({ open, consumerId, onClose }: Props) {
  const currency = useCurrency();
  const close = useCloseAccount();
  const { data: preview, isLoading } = useClosurePreview(consumerId, open);
  const today = useMemo(() => new Date().toISOString().slice(0, 10), []);
  const initial = useMemo<Form>(() => ({ reason: "", closedOn: today, finalReading: null, defective: false }), [today]);
  const money = (v: number) => formatMoney(v, currency);

  return (
    <EditModal<Form>
      open={open} title="Close this account" schema={schema} initial={initial}
      saving={close.isPending} okText="Close the account" okDisabled={!preview?.canClose} onClose={onClose}
      onSave={async (values) => {
        await close.mutateAsync({ id: consumerId, body: { reason: values.reason, closedOn: values.closedOn, finalReading: values.finalReading ?? null, defective: values.defective } });
        onClose();
      }}
    >
      {(control) => (
        <>
          {isLoading && <Spin />}
          {preview && (
            <>
              {preview.blocker && <Alert className="mb-3" type="warning" showIcon message={preview.blocker} />}
              <Descriptions className="mb-3" size="small" column={1} bordered>
                <Descriptions.Item label="Balance">{money(preview.balance)}</Descriptions.Item>
                <Descriptions.Item label="Deposit held">{money(preview.depositHeld)}</Descriptions.Item>
                <Descriptions.Item label="Deposit applied to the balance">{money(preview.depositApplied)}</Descriptions.Item>
                <Descriptions.Item label="Deposit to give back">{money(preview.depositRefund)}</Descriptions.Item>
              </Descriptions>
            </>
          )}
          <TextAreaField control={control} name="reason" label="Reason" required rows={2} maxLength={300} />
          <DateField control={control} name="closedOn" label="Closing date" required />
          {preview?.hasMeter && (
            <>
              <NumberField control={control} name="finalReading" label="Final meter reading" precision={3} hint="Leave empty if the meter can't be read." />
              <SwitchField control={control} name="defective" label="The meter is defective" />
            </>
          )}
        </>
      )}
    </EditModal>
  );
}

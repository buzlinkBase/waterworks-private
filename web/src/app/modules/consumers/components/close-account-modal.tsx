import { useState } from "react";
import { Alert, DatePicker, Descriptions, Form, Input, Modal, Spin } from "antd";
import dayjs from "dayjs";
import { errorText } from "@/app/modules/charges/components/step-modal";
import { useCurrency } from "@/shared/hooks/use-currency";
import { useSettled } from "@/shared/hooks/use-settled";
import { formatMoney } from "@/shared/utils/format";
import { useCloseAccount, useClosurePreview } from "../hooks/use-consumer-queries";
import { useLastReading } from "../hooks/use-last-reading";
import { LastReadingFields, LastUsageCharge } from "./last-usage";

interface Props { open: boolean; consumerId: string; onClose: () => void }

/** Closing an account: the last usage is charged, the deposit pays what is owed, the rest is given back, and the meter comes off. */
export function CloseAccountModal({ open, consumerId, onClose }: Props) {
  const currency = useCurrency();
  const close = useCloseAccount();
  const [reason, setReason] = useState("");
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const last = useLastReading();
  const money = (v: number) => formatMoney(v, currency);

  const day = on?.format("YYYY-MM-DD") ?? null;
  // What is known without a reading stays on screen while a new one is being priced or was refused.
  const facts = useClosurePreview(consumerId, day, null, open);
  const meter = facts.data?.meter;
  const wanted = last.toPrice(meter);
  const asked = useSettled(wanted);
  const priced = useClosurePreview(consumerId, day, asked, open);
  const problem = errorText(priced.error) ?? errorText(facts.error);
  const settling = asked !== wanted || priced.isFetching;
  const preview = priced.data ?? facts.data;
  const charged = !!meter?.needsReading && wanted !== null && !problem && !settling ? priced.data?.meter : null;

  return (
    <Modal open={open} title="Close this account" okText="Close the account" onCancel={onClose} destroyOnHidden maskClosable={false}
      afterClose={() => { setReason(""); setOn(null); last.reset(); }}
      okButtonProps={{ danger: true, disabled: !preview?.canClose || !!problem || settling || !reason.trim() || (!!meter && !last.isComplete(meter)), loading: close.isPending }}
      onOk={async () => {
        await close.mutateAsync({ id: consumerId, body: { reason: reason.trim(), closedOn: day, ...last.body(meter) } });
        onClose();
      }}>
      {facts.isLoading && <Spin />}
      <Form layout="vertical">
        <Form.Item label="Reason" required><Input.TextArea rows={2} maxLength={300} value={reason} onChange={(e) => setReason(e.target.value)} /></Form.Item>
        <Form.Item label="Closing date" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
        {meter && <LastReadingFields value={last.value} onChange={last.change} meter={meter} />}
      </Form>
      {problem && <Alert className="mb-3" type="error" showIcon message={problem} />}
      {charged && <div className="mb-3"><LastUsageCharge charge={charged} /></div>}
      {!problem && preview?.blocker && <Alert className="mb-3" type="warning" showIcon message={preview.blocker} />}
      {preview && (
        <Descriptions size="small" column={1} bordered>
          <Descriptions.Item label="Balance">{money(preview.balance)}</Descriptions.Item>
          {charged && <Descriptions.Item label="Last usage">{money(charged.amount)}</Descriptions.Item>}
          <Descriptions.Item label="Deposit held">{money(preview.depositHeld)}</Descriptions.Item>
          <Descriptions.Item label="Deposit applied">{money(preview.depositApplied)}</Descriptions.Item>
          <Descriptions.Item label="Deposit to give back">{money(preview.depositRefund)}</Descriptions.Item>
        </Descriptions>
      )}
    </Modal>
  );
}

import { useState } from "react";
import { Alert, Checkbox, DatePicker, Form, Input, Modal, Radio, Select } from "antd";
import dayjs, { type Dayjs } from "dayjs";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { openFile } from "@/shared/utils/open-file";
import { useCreateForConsumer } from "../hooks/use-disconnection-queries";
import type { DisconnectionReason } from "../models/disconnection.model";
import { disconnectionApi } from "../services/disconnection.api";
import { REASON_LABEL } from "../utils/order-steps";

const OTHER = "Other";
/** Why consumers ask. The words chosen, or typed for Other, are what the approver and the crew read. */
const REQUEST_REASONS = ["Moving out", "The property will be empty", "Repairs or renovation", "Property sold or transferred", OTHER];

interface Props {
  open: boolean;
  /** The consumer, when it is opened from their page. Without it, one is chosen here. */
  consumer?: { id: string; name: string };
  onClose: () => void;
}

/** An application to disconnect a consumer: at their own request, for a violation, or from their page for unpaid bills. */
export function DisconnectionApplicationModal({ open, consumer, onClose }: Props) {
  const create = useCreateForConsumer();
  const [chosenId, setChosenId] = useState<string | null>(null);
  const [kind, setKind] = useState<DisconnectionReason>("ConsumerRequest");
  const [why, setWhy] = useState<string>();
  const [other, setOther] = useState("");
  const [appliedBy, setAppliedBy] = useState("");
  const [wantedOn, setWantedOn] = useState<Dayjs | null>(null);
  const [notes, setNotes] = useState("");
  const [print, setPrint] = useState(true);

  const consumerId = consumer?.id ?? chosenId;
  const request = kind === "ConsumerRequest";
  const violation = kind === "Violation";
  const detail = (why === OTHER ? other.trim() : why) || null;
  const ready = !!consumerId && (!request || !!detail) && (!violation || !!notes.trim());
  // Unpaid bills have their own list. From a consumer's page it is still one of the reasons.
  const kinds: DisconnectionReason[] = consumer ? ["ConsumerRequest", "Violation", "UnpaidBills"] : ["ConsumerRequest", "Violation"];

  const reset = () => { setChosenId(null); setKind("ConsumerRequest"); setWhy(undefined); setOther(""); setAppliedBy(""); setWantedOn(null); setNotes(""); setPrint(true); };
  return (
    <Modal
      open={open} title={consumer ? `Disconnect ${consumer.name}` : "Disconnection application"} okText="Submit for approval" onCancel={onClose} afterClose={reset} destroyOnHidden
      okButtonProps={{ loading: create.isPending, disabled: !ready }}
      onOk={async () => {
        if (!consumerId) return;
        const order = await create.mutateAsync({
          consumerId, reason: kind, notes: notes.trim() || null, detail: request ? detail : null,
          appliedBy: request ? appliedBy.trim() || null : null, wantedOn: request ? (wantedOn?.format("YYYY-MM-DD") ?? null) : null,
        });
        onClose();
        if (request && print) void openFile(disconnectionApi.applicationPdf(order.id));
      }}
    >
      <Form layout="vertical">
        {!consumer && (
          <Form.Item label="Consumer" required>
            <ConsumerSelect className="w-full" state="Active" value={chosenId} onChange={setChosenId} />
          </Form.Item>
        )}
        <Form.Item label="Reason" required>
          <Radio.Group className="flex flex-col gap-2" value={kind} onChange={(e) => setKind(e.target.value as DisconnectionReason)}
            options={kinds.map((k) => ({ value: k, label: REASON_LABEL[k] }))} />
        </Form.Item>
        {request && (
          <>
            <Form.Item label="Why do they want it?" required>
              <Select placeholder="Choose" value={why} onChange={setWhy} options={REQUEST_REASONS.map((r) => ({ value: r, label: r }))} />
            </Form.Item>
            {why === OTHER && (
              <Form.Item label="Their reason" required>
                <Input autoFocus maxLength={150} value={other} onChange={(e) => setOther(e.target.value)} />
              </Form.Item>
            )}
            <div className="grid gap-x-3 sm:grid-cols-2">
              <Form.Item label="Applied for by" extra="The consumer, or who came for them.">
                <Input maxLength={200} value={appliedBy} onChange={(e) => setAppliedBy(e.target.value)} />
              </Form.Item>
              <Form.Item label="Disconnect on or after" extra="Blank: once approved.">
                <DatePicker className="w-full" value={wantedOn} onChange={setWantedOn} disabledDate={(d) => d.isBefore(dayjs(), "day")} />
              </Form.Item>
            </div>
          </>
        )}
        <Form.Item label={violation ? "What is the violation?" : "Note for the crew"} required={violation}>
          <Input.TextArea rows={2} maxLength={500} value={notes} onChange={(e) => setNotes(e.target.value)} />
        </Form.Item>
        {request && <Checkbox className="mb-4!" checked={print} onChange={(e) => setPrint(e.target.checked)}>Print the application for the consumer to sign</Checkbox>}
      </Form>
      <Alert type="info" showIcon message="Someone else must approve this before the service is cut."
        description={request ? "Anything owed stays on the account. A reconnection fee may apply if they come back." : undefined} />
    </Modal>
  );
}

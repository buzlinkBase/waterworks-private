import { useState } from "react";
import { Checkbox, DatePicker, Form, Input, InputNumber, Modal, Radio, Select } from "antd";
import { CloseCircleOutlined, CloseOutlined, FileSearchOutlined, GiftOutlined, PoweroffOutlined, ToolOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { DecisionButtons, declineWord } from "@/app/modules/approvals/components/decision-buttons";
import { AfterConsumerSelect } from "@/app/modules/structure/components/after-consumer-select";
import { isHalf, LocationFields, NO_COORDINATES } from "@/app/modules/map/components/location-fields";
import { AddMeter } from "@/app/modules/meters/components/add-meter";
import { WithAdd } from "@/shared/components/with-add";
import { useFreeMeters } from "@/app/modules/meters/hooks/use-meter-queries";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useActivate, useApproveApplication, useCancelApplication, useInspect, useInstall, useRejectApplication, useRequestFeeWaiver } from "../hooks/use-application-queries";
import type { Application, ApplicationFee } from "../models/application.model";

type Mode = "inspect" | "reject" | "install" | "waive" | null;

/** Fees a waiver can still be asked for: charged, not paid, and not waived or waiting for a waiver. */
const waivable = (a: Application): ApplicationFee[] => a.fees.filter((f) => f.amount > 0 && !f.paid && f.waiver === null);

/** Approved with fees still open, and no waiver waiting: the consumer pays, or the fees are waived with approval. */
export const canAskForWaiver = (a: Application) =>
  a.status === "Approved" && !a.feesPaid && a.feeWaiver?.status !== "Pending" && a.feeWaiver?.status !== "PartlyApproved" && waivable(a).length > 0;

/** The buttons of one application, by the step it is at. */
export function ApplicationActions({ application: a }: { application: Application }) {
  const [mode, setMode] = useState<Mode>(null);
  const approve = useApproveApplication();
  const cancel = useCancelApplication();
  const activate = useActivate();
  const close = () => setMode(null);
  return (
    <>
      <RowActions>
        {a.status === "Applied" && <PermissionGate permission="waterworks:Service Application:Inspect"><IconAction title="Inspect" icon={<FileSearchOutlined />} write onClick={() => setMode("inspect")} /></PermissionGate>}
        {a.status === "Inspected" && <PermissionGate permission="waterworks:Service Application:Approve"><DecisionButtons approval={a.approval} loading={approve.isPending} onApprove={(note) => approve.mutate({ id: a.id, note })} onReject={() => setMode("reject")} /></PermissionGate>}
        {a.status === "Applied" && <PermissionGate permission="waterworks:Service Application:Approve"><IconAction title="Reject" icon={<CloseOutlined />} danger write onClick={() => setMode("reject")} /></PermissionGate>}
        {canAskForWaiver(a) && <PermissionGate permission="waterworks:Adjustment:Request"><IconAction title="Waive fees (needs approval)" icon={<GiftOutlined />} write onClick={() => setMode("waive")} /></PermissionGate>}
        {a.status === "Approved" && a.feesPaid && <PermissionGate permission="waterworks:Service Application:Install"><IconAction title="Install meter" icon={<ToolOutlined />} write onClick={() => setMode("install")} /></PermissionGate>}
        {a.status === "Installed" && <PermissionGate permission="waterworks:Service Application:Install"><IconAction title="Activate" icon={<PoweroffOutlined />} write loading={activate.isPending} onClick={() => activate.mutate(a.id)} /></PermissionGate>}
        {(a.status === "Applied" || a.status === "Inspected") && <PermissionGate permission="waterworks:Service Application:Create"><IconAction title="Cancel the application" icon={<CloseCircleOutlined />} write onClick={() => cancel.mutate(a.id)} /></PermissionGate>}
      </RowActions>
      <InspectModal application={a} open={mode === "inspect"} onClose={close} />
      <RejectModal application={a} open={mode === "reject"} onClose={close} />
      <InstallModal application={a} open={mode === "install"} onClose={close} />
      <WaiverModal application={a} open={mode === "waive"} onClose={close} />
    </>
  );
}

interface ModalProps { application: Application; open: boolean; onClose: () => void }

function InspectModal({ application: a, open, onClose }: ModalProps) {
  const inspect = useInspect();
  const [passed, setPassed] = useState(true);
  const [notes, setNotes] = useState("");
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const [at, setAt] = useState(NO_COORDINATES);
  /** Undefined until the inspector changes it: the application's own neighbor then stays. */
  const [afterId, setAfterId] = useState<string | null | undefined>();
  return (
    <Modal open={open} title={`Inspect ${a.applicationNumber} · ${a.applicantName}`} okText="Save inspection" onCancel={onClose} destroyOnHidden
      afterClose={() => { setPassed(true); setNotes(""); setOn(null); setAt(NO_COORDINATES); setAfterId(undefined); }}
      okButtonProps={{ disabled: !notes.trim() || isHalf(at), loading: inspect.isPending }}
      onOk={async () => { await inspect.mutateAsync({ id: a.id, body: { passed, notes: notes.trim(), inspectedOn: on?.format("YYYY-MM-DD") ?? null, latitude: at.lat, longitude: at.lng, place: passed && afterId !== undefined ? { afterConsumerId: afterId } : null } }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Result"><Radio.Group optionType="button" value={passed} onChange={(e) => setPassed(e.target.value)} options={[{ value: true, label: "Passed" }, { value: false, label: "Failed" }]} /></Form.Item>
        <Form.Item label="What was found" extra="A failed inspection ends the application."><Input.TextArea autoFocus rows={3} maxLength={1000} value={notes} onChange={(e) => setNotes(e.target.value)} /></Form.Item>
        {passed && (
          <PermissionGate permission="waterworks:Consumer:View">
            <Form.Item label="After which consumer (optional)" extra={`The neighbor on ${a.routeName} the meter reader visits just before this one. Leave blank to put it last.`}>
              <AfterConsumerSelect routeId={a.routeId} value={afterId === undefined ? a.afterConsumerId : afterId} onChange={setAfterId} />
            </Form.Item>
          </PermissionGate>
        )}
        <div className="grid gap-3 sm:grid-cols-3">
          <Form.Item label="Inspected on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
          <LocationFields value={at} onChange={setAt} routeId={a.routeId} />
        </div>
      </Form>
    </Modal>
  );
}

function RejectModal({ application: a, open, onClose }: ModalProps) {
  const reject = useRejectApplication();
  const [reason, setReason] = useState("");
  return (
    <Modal open={open} title={`${declineWord(a.approval)} ${a.applicationNumber} · ${a.applicantName}`} okText={declineWord(a.approval)} onCancel={onClose} afterClose={() => setReason("")}
      okButtonProps={{ danger: true, disabled: !reason.trim(), loading: reject.isPending }}
      onOk={async () => { await reject.mutateAsync({ id: a.id, reason: reason.trim() }); onClose(); }}>
      <Input.TextArea autoFocus rows={3} maxLength={500} placeholder="Why? (required)" value={reason} onChange={(e) => setReason(e.target.value)} />
    </Modal>
  );
}

function WaiverModal({ application: a, open, onClose }: ModalProps) {
  const currency = useCurrency();
  const waive = useRequestFeeWaiver();
  const fees = waivable(a);
  const [feeIds, setFeeIds] = useState<string[]>([]);
  const [reason, setReason] = useState("");
  const chosen = fees.filter((f) => feeIds.includes(f.id)).reduce((sum, f) => sum + f.amount, 0);
  return (
    <Modal open={open} title={`Waive fees for ${a.applicantName}`} okText="Send for approval" onCancel={onClose} destroyOnHidden
      afterClose={() => { setFeeIds([]); setReason(""); }}
      okButtonProps={{ disabled: feeIds.length === 0 || !reason.trim(), loading: waive.isPending }}
      onOk={async () => { await waive.mutateAsync({ id: a.id, body: { feeIds, reason: reason.trim() } }); onClose(); }}>
      <p className="mt-0 text-gray-500">
        For a consumer with an exception. This asks for a credit memo that goes through the memo approval, and someone else must approve it.
        Once approved, the waived fees are closed and the meter can be installed. Fees not waived are still paid at the cashier.
      </p>
      <Form layout="vertical">
        <Form.Item label="Fees to waive" extra={chosen > 0 ? `Waiver: ${formatMoney(Math.min(chosen, a.feesOpen), currency)}${chosen > a.feesOpen ? " (only what is still open)" : ""}` : undefined}>
          <Checkbox.Group className="flex flex-col gap-1" value={feeIds} onChange={(v) => setFeeIds(v as string[])}
            options={fees.map((f) => ({ value: f.id, label: `${f.description}${f.isDeposit ? " (deposit)" : ""} · ${formatMoney(f.amount, currency)}` }))} />
        </Form.Item>
        <Form.Item label="Why" extra="The approver reads this, and it stays on the memo.">
          <Input.TextArea autoFocus rows={3} maxLength={400} value={reason} onChange={(e) => setReason(e.target.value)} placeholder="For example: indigent family, endorsement on file" />
        </Form.Item>
      </Form>
    </Modal>
  );
}

function InstallModal({ application: a, open, onClose }: ModalProps) {
  const install = useInstall();
  const free = useFreeMeters(open);
  const [meterId, setMeterId] = useState<string | null>(null);
  const [reading, setReading] = useState<number | null>(0);
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  return (
    <Modal open={open} title={`Install the meter for ${a.applicantName}`} okText="Install" onCancel={onClose} afterClose={() => { setMeterId(null); setReading(0); setOn(null); free.reset(); }}
      okButtonProps={{ disabled: !meterId || reading === null, loading: install.isPending }}
      onOk={async () => { await install.mutateAsync({ id: a.id, body: { meterId: meterId!, installedOn: on?.format("YYYY-MM-DD") ?? null, initialReading: reading ?? 0 } }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Meter from stock" extra={a.requestedMeterSize ? `Requested size: ${a.requestedMeterSize}` : undefined}>
          <WithAdd add={<AddMeter onCreated={setMeterId} />}>
            <Select showSearch optionFilterProp="label" value={meterId ?? undefined} onChange={setMeterId} options={free.options} onSearch={free.onSearch}
              loading={free.isLoading} notFoundContent="No free meter found. Add one first." />
          </WithAdd>
        </Form.Item>
        <Form.Item label="Reading when installed"><InputNumber className="w-full!" min={0} precision={3} value={reading} onChange={setReading} /></Form.Item>
        <Form.Item label="Installed on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
        <Checkbox checked disabled>The account is activated in the next step.</Checkbox>
      </Form>
    </Modal>
  );
}

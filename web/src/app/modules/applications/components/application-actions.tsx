import { useState } from "react";
import { Checkbox, DatePicker, Form, Input, InputNumber, Modal, Radio, Select } from "antd";
import { CloseCircleOutlined, CloseOutlined, FileSearchOutlined, PoweroffOutlined, ToolOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { DecisionButtons, declineWord } from "@/app/modules/approvals/components/decision-buttons";
import { useMeters } from "@/app/modules/meters/hooks/use-meter-queries";
import { useActivate, useApproveApplication, useCancelApplication, useInspect, useInstall, useRejectApplication } from "../hooks/use-application-queries";
import type { Application } from "../models/application.model";

type Mode = "inspect" | "reject" | "install" | null;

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
        {a.status === "Approved" && a.feesPaid && <PermissionGate permission="waterworks:Service Application:Install"><IconAction title="Install meter" icon={<ToolOutlined />} write onClick={() => setMode("install")} /></PermissionGate>}
        {a.status === "Installed" && <PermissionGate permission="waterworks:Service Application:Install"><IconAction title="Activate" icon={<PoweroffOutlined />} write loading={activate.isPending} onClick={() => activate.mutate(a.id)} /></PermissionGate>}
        {(a.status === "Applied" || a.status === "Inspected") && <PermissionGate permission="waterworks:Service Application:Create"><IconAction title="Cancel the application" icon={<CloseCircleOutlined />} write onClick={() => cancel.mutate(a.id)} /></PermissionGate>}
      </RowActions>
      <InspectModal application={a} open={mode === "inspect"} onClose={close} />
      <RejectModal application={a} open={mode === "reject"} onClose={close} />
      <InstallModal application={a} open={mode === "install"} onClose={close} />
    </>
  );
}

interface ModalProps { application: Application; open: boolean; onClose: () => void }

function InspectModal({ application: a, open, onClose }: ModalProps) {
  const inspect = useInspect();
  const [passed, setPassed] = useState(true);
  const [notes, setNotes] = useState("");
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const [lat, setLat] = useState<number | null>(null);
  const [lng, setLng] = useState<number | null>(null);
  return (
    <Modal open={open} title={`Inspect ${a.applicationNumber} · ${a.applicantName}`} okText="Save inspection" onCancel={onClose} destroyOnHidden
      afterClose={() => { setPassed(true); setNotes(""); setOn(null); setLat(null); setLng(null); }}
      okButtonProps={{ disabled: !notes.trim(), loading: inspect.isPending }}
      onOk={async () => { await inspect.mutateAsync({ id: a.id, body: { passed, notes: notes.trim(), inspectedOn: on?.format("YYYY-MM-DD") ?? null, latitude: lat, longitude: lng } }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Result"><Radio.Group optionType="button" value={passed} onChange={(e) => setPassed(e.target.value)} options={[{ value: true, label: "Passed" }, { value: false, label: "Failed" }]} /></Form.Item>
        <Form.Item label="What was found" extra="A failed inspection ends the application."><Input.TextArea autoFocus rows={3} maxLength={1000} value={notes} onChange={(e) => setNotes(e.target.value)} /></Form.Item>
        <div className="grid gap-3 sm:grid-cols-3">
          <Form.Item label="Inspected on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
          <Form.Item label="Latitude"><InputNumber className="w-full" min={-90} max={90} precision={6} value={lat} onChange={setLat} /></Form.Item>
          <Form.Item label="Longitude"><InputNumber className="w-full" min={-180} max={180} precision={6} value={lng} onChange={setLng} /></Form.Item>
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

function InstallModal({ application: a, open, onClose }: ModalProps) {
  const install = useInstall();
  const { data: meters } = useMeters({ state: "InStock", page: 1, pageSize: 100 }, open);
  const [meterId, setMeterId] = useState<string | null>(null);
  const [reading, setReading] = useState<number | null>(0);
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  return (
    <Modal open={open} title={`Install the meter for ${a.applicantName}`} okText="Install" onCancel={onClose} afterClose={() => { setMeterId(null); setReading(0); setOn(null); }}
      okButtonProps={{ disabled: !meterId || reading === null, loading: install.isPending }}
      onOk={async () => { await install.mutateAsync({ id: a.id, body: { meterId: meterId!, installedOn: on?.format("YYYY-MM-DD") ?? null, initialReading: reading ?? 0 } }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Meter from stock" extra={a.requestedMeterSize ? `Requested size: ${a.requestedMeterSize}` : undefined}>
          <Select showSearch optionFilterProp="label" value={meterId ?? undefined} onChange={setMeterId}
            options={(meters?.items ?? []).map((m) => ({ value: m.id, label: `${m.meterNo}${m.size ? ` · ${m.size}` : ""}` }))} />
        </Form.Item>
        <div className="grid gap-3 sm:grid-cols-2">
          <Form.Item label="Reading when installed"><InputNumber className="w-full" min={0} precision={3} value={reading} onChange={setReading} /></Form.Item>
          <Form.Item label="Installed on" extra="Today if empty."><DatePicker className="w-full" value={on} onChange={setOn} disabledDate={(d) => d.isAfter(dayjs(), "day")} /></Form.Item>
        </div>
        <Checkbox checked disabled>The account is activated in the next step.</Checkbox>
      </Form>
    </Modal>
  );
}

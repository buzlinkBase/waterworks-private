import { useEffect, useState } from "react";
import { Alert, AutoComplete, Checkbox, DatePicker, Form, Input, InputNumber, Modal, Radio, Select } from "antd";
import dayjs from "dayjs";
import { AddMeter } from "@/app/modules/meters/components/add-meter";
import { useFreeMeters } from "@/app/modules/meters/hooks/use-meter-queries";
import { WithAdd } from "@/shared/components/with-add";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { choices, CONDITION_LABEL, HOLD_LABEL } from "../constants/label.const";
import { useCrewChoices } from "../hooks/use-choices";
import { useAssignJob, useChargeJob, useCrews, useFinishJob, useHoldJob, useMaintenanceRules, useResumeJob, useStartJob, useVerifyJob } from "../hooks/use-maintenance-queries";
import type { AssetCondition, HoldReason, JobOrderDetail, Person } from "../models/maintenance.model";
import { hoursWorked, isWorking, suggestUse, toLines, type LineDraft } from "../utils/job-rules";
import { AddCrew } from "./add-maintenance";
import { JobLinesEditor } from "./job-lines-editor";
import { PersonSelect } from "./person-select";

export interface JobModalProps { detail: JobOrderDetail; open: boolean; onClose: () => void }

/** When it happened, for the office that types in what the crew wrote on paper. */
function WhenField({ label, value, onChange }: { label: string; value: dayjs.Dayjs | null; onChange: (v: dayjs.Dayjs | null) => void }) {
  return (
    <Form.Item label={label} extra="Now if empty.">
      <DatePicker className="w-full" showTime={{ format: "HH:mm" }} format="MMM D, YYYY h:mm A" value={value} onChange={onChange} disabledDate={(d) => d.isAfter(dayjs(), "day")} />
    </Form.Item>
  );
}

export function AssignModal({ detail: { job }, open, onClose }: JobModalProps) {
  const assign = useAssignJob();
  const [crewId, setCrewId] = useState<string | null>(null);
  const [technician, setTechnician] = useState<Person | null>(null);
  const [on, setOn] = useState<dayjs.Dayjs | null>(null);
  const [note, setNote] = useState("");
  const crews = useCrewChoices(crewId, open);
  useEffect(() => {
    if (!open) return;
    setCrewId(job.crewId); setTechnician(job.technicianName ? { employeeId: job.technicianEmployeeId, userId: job.technicianUserId, name: job.technicianName } : null); setOn(job.scheduledOn ? dayjs(job.scheduledOn) : null); setNote("");
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);
  const nobody = !crewId && !technician;
  return (
    <Modal open={open} title={`Assign ${job.jobNumber}`} okText="Save" onCancel={onClose} okButtonProps={{ loading: assign.isPending, disabled: nobody && isWorking(job.status) }}
      onOk={async () => { await assign.mutateAsync({ id: job.id, body: { crewId, technicianEmployeeId: technician?.employeeId ?? null, technicianUserId: technician?.userId ?? null, scheduledOn: on?.format("YYYY-MM-DD") ?? null, note: note.trim() || null } }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Crew"><WithAdd add={<AddCrew onCreated={setCrewId} />}><Select allowClear showSearch optionFilterProp="label" placeholder="No crew" value={crewId ?? undefined} onChange={(v) => setCrewId(v ?? null)} options={crews} /></WithAdd></Form.Item>
        <Form.Item label="Technician" extra="An employee in Admin. A crew alone is enough. The job shows on My jobs if they sign in.">{open && <PersonSelect placeholder="Nobody in particular" value={technician} onChange={setTechnician} />}</Form.Item>
        <Form.Item label="Do it on"><DatePicker className="w-full" format="MMM D, YYYY" value={on} onChange={setOn} /></Form.Item>
        <Form.Item label="Note"><Input maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} /></Form.Item>
      </Form>
      {nobody && job.status === "Assigned" && <Alert type="info" showIcon message="Nobody is chosen: the job goes back to Ready." />}
    </Modal>
  );
}

/** Start, or go on after a hold. */
export function GoModal({ detail: { job }, open, onClose, resume = false }: JobModalProps & { resume?: boolean }) {
  const start = useStartJob();
  const back = useResumeJob();
  const run = resume ? back : start;
  const [at, setAt] = useState<dayjs.Dayjs | null>(null);
  const [note, setNote] = useState("");
  return (
    <Modal open={open} title={`${resume ? "Resume" : "Start"} ${job.jobNumber}`} okText={resume ? "Resume" : "Start"} onCancel={onClose} afterClose={() => { setAt(null); setNote(""); }} okButtonProps={{ loading: run.isPending }}
      onOk={async () => { await run.mutateAsync({ id: job.id, body: { at: at?.toISOString() ?? null, note: note.trim() || null } }); onClose(); }}>
      <Form layout="vertical">
        <WhenField label={resume ? "Work went on at" : "Work started at"} value={at} onChange={setAt} />
        <Form.Item label="Note"><Input maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} /></Form.Item>
      </Form>
    </Modal>
  );
}

export function HoldModal({ detail: { job }, open, onClose }: JobModalProps) {
  const hold = useHoldJob();
  const { data: rules } = useMaintenanceRules();
  const [reason, setReason] = useState<HoldReason | null>(null);
  const [note, setNote] = useState("");
  const [at, setAt] = useState<dayjs.Dayjs | null>(null);
  return (
    <Modal open={open} title={`Put ${job.jobNumber} on hold`} okText="Put on hold" onCancel={onClose} afterClose={() => { setReason(null); setNote(""); setAt(null); }}
      okButtonProps={{ disabled: !reason || (reason === "Other" && !note.trim()), loading: hold.isPending }}
      onOk={async () => { await hold.mutateAsync({ id: job.id, body: { reason: reason!, note: note.trim() || null, at: at?.toISOString() ?? null } }); onClose(); }}>
      {rules?.holdPauses && <p className="mt-0 text-gray-500">The time on hold doesn't count against the time to finish.</p>}
      <Form layout="vertical">
        <Form.Item label="Why" required><Select placeholder="What it waits for" value={reason ?? undefined} onChange={setReason} options={choices(HOLD_LABEL)} /></Form.Item>
        <Form.Item label="Note" required={reason === "Other"}><Input.TextArea rows={2} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} /></Form.Item>
        <WhenField label="On hold since" value={at} onChange={setAt} />
      </Form>
    </Modal>
  );
}

/** What was found and done. Replacing the consumer's meter is part of it, so the old meter's last usage is billed and the new one starts right. */
export function FinishModal({ detail, open, onClose }: JobModalProps) {
  const { job } = detail;
  const finish = useFinishJob();
  const currency = useCurrency();
  const { data: rules } = useMaintenanceRules();
  const free = useFreeMeters(open && !!job.consumerId);
  const [cause, setCause] = useState("");
  const [action, setAction] = useState("");
  const [lost, setLost] = useState<number | null>(null);
  const [at, setAt] = useState<dayjs.Dayjs | null>(null);
  const [pays, setPays] = useState(job.isChargeable);
  const [condition, setCondition] = useState<AssetCondition | null>(null);
  const [swapped, setSwapped] = useState(false);
  const [meterId, setMeterId] = useState<string | null>(null);
  const [newReading, setNewReading] = useState<number | null>(0);
  const [oldReading, setOldReading] = useState<number | null>(null);
  const [unreadable, setUnreadable] = useState(false);
  const [why, setWhy] = useState("");
  const [faulty, setFaulty] = useState(true);
  // Until something in it is changed, the hours follow the time it was finished.
  const [changed, setLines] = useState<LineDraft[] | null>(null);
  const { data: crews } = useCrews(open);
  const lines = changed ?? suggestUse(detail, crews, hoursWorked(job, at?.toDate() ?? new Date()));
  const used = toLines(lines, true);
  useEffect(() => {
    if (!open) return;
    // Work sent back keeps what was written the first time.
    setCause(detail.cause ?? ""); setAction(detail.actionTaken ?? ""); setLost(detail.waterLost); setPays(job.isChargeable);
    setAt(null); setCondition(null); setSwapped(false); setMeterId(null); setNewReading(0); setOldReading(null); setUnreadable(false); setWhy(""); setFaulty(true); setLines(null);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);
  const left = detail.tasks.filter((t) => !t.doneAt).length;
  const blocked = !!rules?.checklistRequired && left > 0;
  const hadMeter = !!detail.meterNo;
  const meterReady = !swapped || (!!meterId && newReading !== null && (!hadMeter || (unreadable ? !!why.trim() : oldReading !== null)));
  const ready = !blocked && used !== null && !!action.trim() && (job.kind !== "Corrective" || !!cause.trim()) && meterReady;
  return (
    <Modal open={open} title={`Finish ${job.jobNumber}`} okText="Work is done" width={860} onCancel={onClose} maskClosable={false} okButtonProps={{ disabled: !ready, loading: finish.isPending }}
      onOk={async () => {
        await finish.mutateAsync({ id: job.id, body: {
          cause: cause.trim() || null, actionTaken: action.trim(), waterLost: lost, at: at?.toISOString() ?? null, isChargeable: job.consumerId ? pays : null, assetCondition: condition,
          newMeterId: swapped ? meterId : null, newMeterReading: swapped ? (newReading ?? 0) : 0, oldReading: swapped && hadMeter && !unreadable ? oldReading : null, unreadableReason: swapped && hadMeter && unreadable ? why.trim() : null, oldMeterDefective: faulty, lines: used,
        } });
        onClose();
      }}>
      {blocked && <Alert className="mb-4" type="warning" showIcon message={`${left} line${left === 1 ? "" : "s"} of the checklist ${left === 1 ? "is" : "are"} not ticked yet.`} />}
      <Form layout="vertical">
        <Form.Item label="What caused it" required={job.kind === "Corrective"}>
          <AutoComplete className="w-full" maxLength={100} placeholder="Choose, or type another" value={cause} onChange={setCause} options={(rules?.causes ?? []).map((c) => ({ value: c }))} />
        </Form.Item>
        <Form.Item label="What was done" required><Input.TextArea rows={3} maxLength={1000} value={action} onChange={(e) => setAction(e.target.value)} /></Form.Item>
        <div className="grid gap-x-3 sm:grid-cols-2">
          <WhenField label="Finished at" value={at} onChange={setAt} />
          {job.isLeak && <Form.Item label="Water lost, estimated" extra={rules?.waterCost && lost ? `Costs ${formatMoney(lost * rules.waterCost, currency)} to produce.` : "For the water balance and the leak report."}><InputNumber className="w-full!" min={0} precision={3} suffix="m³" value={lost} onChange={setLost} /></Form.Item>}
          {job.assetId && <Form.Item label={`Condition of ${job.assetName} now`}><Select allowClear placeholder="No change" value={condition ?? undefined} onChange={(v) => setCondition(v ?? null)} options={choices(CONDITION_LABEL)} /></Form.Item>}
        </div>
        <Form.Item label="Materials, labor and other costs used" extra="The people the job was given to, for the hours it took. Correct them and add the materials.">
          <JobLinesEditor value={lines} onChange={setLines} used crewId={job.crewId} />
        </Form.Item>
        {job.consumerId && <Form.Item><Checkbox checked={pays} onChange={(e) => setPays(e.target.checked)}>The consumer pays for this repair</Checkbox></Form.Item>}
        {job.consumerId && <Form.Item><Checkbox checked={swapped} onChange={(e) => setSwapped(e.target.checked)}>{hadMeter ? `Meter ${detail.meterNo} was replaced` : "A meter was fitted"}</Checkbox></Form.Item>}
        {swapped && (
          <>
            {hadMeter && (
              <>
                <Form.Item label={`Last reading of ${detail.meterNo}`} required={!unreadable} extra="What was used since the last bill is charged now.">
                  <InputNumber className="w-full!" min={0} precision={3} disabled={unreadable} value={oldReading} onChange={setOldReading} />
                </Form.Item>
                <Form.Item><Checkbox checked={unreadable} onChange={(e) => setUnreadable(e.target.checked)}>It could not be read</Checkbox></Form.Item>
                {unreadable && <Form.Item label="Why" required extra="The usage is charged up to the last reading on file."><Input maxLength={200} value={why} onChange={(e) => setWhy(e.target.value)} /></Form.Item>}
                <Form.Item><Checkbox checked={faulty} onChange={(e) => setFaulty(e.target.checked)}>It is faulty (keep it out of stock)</Checkbox></Form.Item>
              </>
            )}
            <Form.Item label="New meter from stock" required>
              <WithAdd add={<AddMeter onCreated={setMeterId} />}>
                <Select showSearch optionFilterProp="label" value={meterId ?? undefined} onChange={setMeterId} options={free.options} onSearch={free.onSearch} loading={free.isLoading} notFoundContent="No free meter found. Add one first." />
              </WithAdd>
            </Form.Item>
            <Form.Item label="Its reading when installed" required><InputNumber className="w-full!" min={0} precision={3} value={newReading} onChange={setNewReading} /></Form.Item>
          </>
        )}
      </Form>
    </Modal>
  );
}

export function VerifyModal({ detail, open, onClose }: JobModalProps) {
  const verify = useVerifyJob();
  const [passed, setPassed] = useState(true);
  const [note, setNote] = useState("");
  const { job } = detail;
  return (
    <Modal open={open} title={`Check ${job.jobNumber}`} okText={passed ? "Close the job" : "Send back"} onCancel={onClose} afterClose={() => { setPassed(true); setNote(""); }}
      okButtonProps={{ danger: !passed, disabled: !passed && !note.trim(), loading: verify.isPending }}
      onOk={async () => { await verify.mutateAsync({ id: job.id, body: { passed, note: note.trim() || null } }); onClose(); }}>
      <p className="mt-0 text-gray-500">{detail.doneBy} recorded: {detail.actionTaken}</p>
      <Form layout="vertical">
        <Form.Item label="The work is"><Radio.Group optionType="button" value={passed} onChange={(e) => setPassed(e.target.value as boolean)} options={[{ value: true, label: "Good" }, { value: false, label: "Not finished yet" }]} /></Form.Item>
        <Form.Item label={passed ? "Note" : "What is still wrong"} required={!passed} extra={passed ? (detail.requests.length > 0 ? `Closing it also resolves ${detail.requests.map((r) => r.requestNumber).join(", ")}. Its costs can't change after this.` : "Its costs can't change after this.") : "The crew gets the job back with this note. It counts as work sent back."}>
          <Input.TextArea rows={3} maxLength={500} value={note} onChange={(e) => setNote(e.target.value)} />
        </Form.Item>
      </Form>
    </Modal>
  );
}

export function ChargeModal({ detail: { job }, open, onClose }: JobModalProps) {
  const currency = useCurrency();
  const charge = useChargeJob();
  const [amount, setAmount] = useState<number | null>(null);
  const [description, setDescription] = useState("");
  const [spread, setSpread] = useState(false);
  const [bills, setBills] = useState<number | null>(3);
  useEffect(() => {
    if (open) { setAmount(job.actualCost || null); setDescription("Repair"); setSpread(false); setBills(3); }
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [open]);
  const each = spread && amount && bills ? Math.round((amount / bills) * 100) / 100 : null;
  return (
    <Modal open={open} title={`Charge ${job.consumerName}`} okText="Charge" onCancel={onClose} okButtonProps={{ disabled: !amount || (spread && (!bills || bills < 2)), loading: charge.isPending }}
      onOk={async () => { await charge.mutateAsync({ id: job.id, body: { amount: amount!, description: description.trim() || null, bills: spread ? bills : null } }); onClose(); }}>
      <Form layout="vertical">
        <Form.Item label="Amount" required extra={`The job cost ${formatMoney(job.actualCost, currency)}.`}><InputNumber className="w-full!" min={0.01} precision={2} value={amount} onChange={setAmount} /></Form.Item>
        <Form.Item label="For" extra="Shown on the consumer's ledger and bill."><Input maxLength={80} value={description} onChange={(e) => setDescription(e.target.value)} /></Form.Item>
        <Form.Item label="Paid"><Radio.Group optionType="button" value={spread} onChange={(e) => setSpread(e.target.value as boolean)} options={[{ value: false, label: "At once" }, { value: true, label: "In installments" }]} /></Form.Item>
        {spread && <Form.Item label="Over how many bills" required extra={each ? `${formatMoney(each, currency)} on each bill, ${formatMoney(each * bills!, currency)} in all.` : undefined}><InputNumber className="w-full!" min={2} max={120} precision={0} value={bills} onChange={setBills} /></Form.Item>}
      </Form>
    </Modal>
  );
}

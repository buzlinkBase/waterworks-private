import { useState } from "react";
import { Dropdown, notification, type MenuProps } from "antd";
import { MoreOutlined, PrinterOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { Button } from "@onepunch/ui/components/button/button";
import { DecisionButtons, declineWord } from "@/app/modules/approvals/components/decision-buttons";
import { openFile } from "@/shared/utils/open-file";
import { JOB_ASSIGN, JOB_CHARGE, JOB_CREATE, JOB_EXECUTE, JOB_VERIFY, MAINTENANCE_MANAGE } from "../constants/permission.const";
import { useApproveJob, useCancelJob, useCancelJobCharge, useJobNote, useRejectJob } from "../hooks/use-maintenance-queries";
import type { JobOrderDetail } from "../models/maintenance.model";
import { jobApi } from "../services/maintenance.api";
import { isOpen, isPlanning, isWorking } from "../utils/job-rules";
import { InterruptionModal } from "./interruption-modal";
import { JobFormModal } from "./job-form-modal";
import { AssignModal, ChargeModal, FinishModal, GoModal, HoldModal, VerifyModal } from "./job-step-modals";
import { ReasonModal } from "./reason-modal";

type Mode = "edit" | "follow" | "assign" | "start" | "hold" | "resume" | "finish" | "verify" | "charge" | "uncharge" | "note" | "cancel" | "reject" | "interruption";

/** What this person can do with the job now: the next step as a button, the rest in the menu beside it. */
export function JobActions({ detail }: { detail: JobOrderDetail }) {
  const { job } = detail;
  const navigate = useNavigate();
  const [mode, setMode] = useState<Mode | null>(null);
  const close = () => setMode(null);
  const [mayPlan, mayAssign, mayWork, mayVerify, mayCharge, mayManage] = [useHasPermission(JOB_CREATE), useHasPermission(JOB_ASSIGN), useHasPermission(JOB_EXECUTE), useHasPermission(JOB_VERIFY), useHasPermission(JOB_CHARGE), useHasPermission(MAINTENANCE_MANAGE)];
  const approve = useApproveJob();
  const reject = useRejectJob();
  const cancel = useCancelJob();
  const uncharge = useCancelJobCharge();
  const note = useJobNote();
  const s = job.status;
  const charged = detail.charges.some((c) => !c.cancelledAt);
  const go = (next: JobOrderDetail) => void navigate({ to: "/job-orders/$id", params: { id: next.job.id } } as never);
  const modal = (name: Mode) => ({ detail, open: mode === name, onClose: close });

  const more: MenuProps["items"] = [
    ...(mayAssign && (isPlanning(s) && s !== "ForApproval" || isWorking(s)) ? [{ key: "assign", label: job.crewId || job.technicianUserId ? "Give to someone else" : "Assign" }] : []),
    ...(mayPlan && isPlanning(s) ? [{ key: "edit", label: "Change the job" }] : []),
    ...(mayWork && s === "InProgress" ? [{ key: "hold", label: "Put on hold" }] : []),
    ...(mayPlan || mayAssign || mayWork || mayVerify ? [{ key: "note", label: "Add a note" }] : []),
    ...(mayManage && isOpen(s) ? [{ key: "interruption", label: "Announce a water interruption" }] : []),
    ...(mayPlan && (s === "Done" || s === "Closed") ? [{ key: "follow", label: "Make a follow-up job" }] : []),
    ...(mayCharge && charged ? [{ key: "uncharge", label: "Take the charge back", danger: true }] : []),
    ...(mayPlan && (isPlanning(s) || isWorking(s)) ? [{ key: "cancel", label: "Cancel the job", danger: true }] : []),
  ];

  return (
    <>
      <Button icon={<PrinterOutlined />} onClick={() => void openFile(jobApi.printUrl(job.id))}>{job.doneAt ? "Print the report" : "Print the form"}</Button>
      {s === "ForApproval" && <DecisionButtons approval={detail.approval} loading={approve.isPending} onApprove={(n) => approve.mutate({ id: job.id, body: n })} onReject={() => setMode("reject")} />}
      {s === "Ready" && mayAssign && <Button type="primary" onClick={() => setMode("assign")}>Assign</Button>}
      {(s === "Assigned" || s === "Ready") && mayWork && <Button type={s === "Assigned" || !mayAssign ? "primary" : "default"} onClick={() => setMode("start")}>Start</Button>}
      {s === "InProgress" && mayWork && <Button type="primary" onClick={() => setMode("finish")}>Finish</Button>}
      {s === "OnHold" && mayWork && <Button type="primary" onClick={() => setMode("resume")}>Resume</Button>}
      {s === "Done" && mayVerify && detail.canVerify && <Button type="primary" onClick={() => setMode("verify")}>Check the work</Button>}
      {s === "Closed" && mayCharge && job.isChargeable && !charged && <Button type="primary" onClick={() => setMode("charge")}>Charge the consumer</Button>}
      {more.length > 0 && <Dropdown trigger={["click"]} menu={{ items: more, onClick: ({ key }) => setMode(key as Mode) }}><Button icon={<MoreOutlined />} aria-label="More actions" /></Dropdown>}

      <AssignModal {...modal("assign")} />
      <GoModal {...modal("start")} />
      <GoModal {...modal("resume")} resume />
      <HoldModal {...modal("hold")} />
      <FinishModal {...modal("finish")} />
      <VerifyModal {...modal("verify")} />
      <ChargeModal {...modal("charge")} />
      <JobFormModal open={mode === "edit"} editing={detail} onClose={close} />
      <JobFormModal open={mode === "follow"} after={detail} onClose={close} onSaved={go} />
      <InterruptionModal open={mode === "interruption"} job={job} onClose={close} onSaved={(i) => notification.success({ message: `${i.interruptionNumber} saved. Print the notice on the Water interruptions page.` })} />
      <ReasonModal open={mode === "note"} title={`Note on ${job.jobNumber}`} okText="Add" plain placeholder="What others should know" loading={note.isPending} onClose={close} onSave={(body) => note.mutateAsync({ id: job.id, body })} />
      <ReasonModal open={mode === "reject"} title={`${declineWord(detail.approval)} ${job.jobNumber}`} okText={declineWord(detail.approval)} loading={reject.isPending} onClose={close} onSave={(body) => reject.mutateAsync({ id: job.id, body })}>
        {detail.requests.length > 0 && "Its service requests wait for a decision again."}
      </ReasonModal>
      <ReasonModal open={mode === "cancel"} title={`Cancel ${job.jobNumber}`} okText="Cancel the job" loading={cancel.isPending} onClose={close} onSave={(body) => cancel.mutateAsync({ id: job.id, body })}>
        {detail.requests.length > 0 && "Its service requests wait for a decision again."}
      </ReasonModal>
      <ReasonModal open={mode === "uncharge"} title="Take the charge back" okText="Take it back" loading={uncharge.isPending} onClose={close} onSave={(body) => uncharge.mutateAsync({ id: job.id, body })}>
        This can't be done once any of it is paid or on a bill.
      </ReasonModal>
    </>
  );
}

import { Alert, Card, Steps, Typography } from "antd";
import { CheckCircleOutlined, CloseCircleOutlined, LoadingOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { LOCATION_LABEL, SETUP_STEP_LABEL } from "../constants/label.const";
import type { LocationStatus } from "../models/location-status.model";
import { stepProgress, type SetupView } from "../utils/setup-view";

const { Paragraph, Title } = Typography;

/** The permission that lets someone set a location up. */
export const SETUP_PERMISSION = "waterworks:Location Settings:Edit";

interface Props {
  view: Exclude<SetupView, "ready">;
  status: LocationStatus;
  starting: boolean;
  onSetup: () => void;
}

/** "Set up this location": the form before it runs, its progress while it runs, and the retry after a failure. */
export function SetupLocationCard({ view, status, starting, onSetup }: Props) {
  const steps = stepProgress(status);
  const stepStatus = (state: string, index: number) =>
    view === "failed" && steps[index].step === status.step
      ? "error"
      : state === "done"
        ? "finish"
        : state === "current"
          ? "process"
          : "wait";

  return (
    <Card className="max-w-3xl">
      <Title level={4} className="mt-0">
        {view === "running"
          ? LOCATION_LABEL.RUNNING_TITLE
          : view === "failed"
            ? LOCATION_LABEL.FAILED_TITLE
            : LOCATION_LABEL.SETUP_TITLE}
      </Title>

      {view === "ask-owner" ? (
        <Alert type="info" showIcon message={LOCATION_LABEL.ASK_OWNER} />
      ) : (
        <Paragraph type="secondary">{LOCATION_LABEL.SETUP_INTRO}</Paragraph>
      )}

      {view === "failed" && status.error && (
        <Alert type="error" showIcon className="mb-4" message={status.error} />
      )}

      {(view === "running" || view === "failed") && (
        <Steps
          orientation="vertical"
          size="small"
          className="mb-4"
          items={steps.map(({ step, state }, index) => ({
            title: SETUP_STEP_LABEL[step] ?? step,
            status: stepStatus(state, index),
            icon:
              state === "done" ? (
                <CheckCircleOutlined />
              ) : view === "failed" && step === status.step ? (
                <CloseCircleOutlined />
              ) : state === "current" ? (
                <LoadingOutlined />
              ) : undefined,
          }))}
        />
      )}

      {(view === "start" || view === "failed") && (
        <PermissionGate permission={SETUP_PERMISSION}>
          <Button type="primary" loading={starting} onClick={onSetup}>
            {view === "failed" ? LOCATION_LABEL.RETRY_BUTTON : LOCATION_LABEL.SETUP_BUTTON}
          </Button>
        </PermissionGate>
      )}
    </Card>
  );
}

import { Card, List, Typography } from "antd";
import { CheckCircleFilled, RightOutlined } from "@ant-design/icons";
import { Link } from "@tanstack/react-router";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { useSubscriptionState } from "@onepunch/core/subscription/hooks/use-subscription-state";
import { canSeeNavItem, guidedSteps } from "@/app/layouts/main-layout/navigation";
import { useSetupChecklist } from "@/app/modules/location/hooks/use-checklist";

/** What to do first in a location that has just been set up: the menu's own steps, in the menu's order. */
export function GetStartedCard() {
  const { data: checklist } = useSetupChecklist();
  const { lockFor } = useSubscriptionState();
  const doneOf = (key?: string) => (key ? checklist?.find((i) => i.key === key)?.done : undefined);
  const required = checklist?.filter((i) => i.required) ?? [];
  const left = required.filter((i) => !i.done).length;
  const steps = guidedSteps().filter((s) => canSeeNavItem(s, (...codes) => authStorage.hasAnyPermission(...codes), (feature) => !lockFor([feature])));

  return (
    <Card title="Get started" className="max-w-3xl" extra={checklist && <Typography.Text type="secondary">{left === 0 ? "Ready to bill" : `${left} of ${required.length} required steps left`}</Typography.Text>}>
      <List itemLayout="horizontal" dataSource={steps} renderItem={(step) => (
        <List.Item>
          <Link to={step.path as never} className="flex w-full items-center justify-between gap-4">
            <span>
              <Typography.Text strong>{step.number}. {step.guide.title}</Typography.Text>{doneOf(step.guide.checklistKey) && <CheckCircleFilled className="ml-2" style={{ color: "#52c41a" }} />}
              <br />
              <Typography.Text type="secondary">{step.guide.description}</Typography.Text>
            </span>
            <RightOutlined />
          </Link>
        </List.Item>
      )} />
    </Card>
  );
}

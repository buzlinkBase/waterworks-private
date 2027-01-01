import { Link, useRouterState } from "@tanstack/react-router";
import { ArrowRightOutlined } from "@ant-design/icons";
import { Typography } from "antd";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { useSubscriptionState } from "@onepunch/core/subscription/hooks/use-subscription-state";
import { canSeeNavItem, nextGuidedStep } from "./navigation";

/** At the foot of a page that is a step of getting started: the next step this person may open. Shown only until the migration is declared complete (see main-layout). */
export function NextStep() {
  const pathname = useRouterState({ select: (s) => s.location.pathname });
  const { lockFor } = useSubscriptionState();
  const next = nextGuidedStep(pathname, (item) => canSeeNavItem(item, (...codes) => authStorage.hasAnyPermission(...codes), (feature) => !lockFor([feature])));
  if (!next) return null;
  return (
    <div className="mt-8 flex items-center justify-between gap-4 border-t border-gray-200 pt-4">
      <Typography.Text type="secondary">Next, step {next.number}: {next.guide.title}</Typography.Text>
      <Link to={next.path as never} className="font-medium">{next.label} <ArrowRightOutlined /></Link>
    </div>
  );
}

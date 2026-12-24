import { Alert, Result, Spin, Typography } from "antd";
import { Navigate } from "@tanstack/react-router";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { useCompanyDetails } from "@onepunch/core/company/use-company-details";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { useSubscriptionState } from "@onepunch/core/subscription/hooks/use-subscription-state";
import { canSeeNavItem, WATERWORKS_NAV } from "@/app/layouts/main-layout/navigation";
import { useMigration } from "@/app/modules/migration/hooks/use-migration";
import { LOCATION_LABEL } from "@/app/modules/location/constants/label.const";
import { SETUP_PERMISSION, SetupLocationCard } from "@/app/modules/location/components/setup-location-card";
import { useLocationStatus, useSetupLocation } from "@/app/modules/location/hooks/use-location-queries";
import { getSetupView } from "@/app/modules/location/utils/setup-view";
import { landingPath } from "./utils/landing";

const loading = <div className="flex h-64 items-center justify-center"><Spin /></div>;

/** Not a page of its own: it sets the location up the first time, then sends each person to where they work. */
export default function Home() {
  const { data: company } = useCompanyDetails();
  const { data: status, isLoading, isError, refetch } = useLocationStatus();
  const setup = useSetupLocation();
  const canSetUp = useHasPermission(SETUP_PERMISSION);
  const migration = useMigration();
  const { lockFor } = useSubscriptionState();

  if (isLoading) return loading;
  if (isError || !status) {
    return <Alert type="error" showIcon message={LOCATION_LABEL.STATUS_ERROR} action={<a onClick={() => void refetch()}>Retry</a>} />;
  }

  const view = getSetupView(status, canSetUp);
  if (view !== "ready") {
    return (
      <div className="flex flex-col gap-4">
        <Typography.Title level={3} className="m-0">{company?.name ?? "Water Works"}</Typography.Title>
        <SetupLocationCard view={view} status={status} starting={setup.isPending} onSetup={() => setup.mutate()} />
      </div>
    );
  }

  // Wait for the answer; if it can't be had, carry on as if the migration were over.
  if (migration.isLoading) return loading;
  const visible = WATERWORKS_NAV.flatMap((g) => g.items)
    .filter((item) => canSeeNavItem(item, (...codes) => authStorage.hasAnyPermission(...codes), (feature) => !lockFor([feature])))
    .map((item) => item.path);
  const to = landingPath(visible, {
    migrating: migration.data?.completedAt === null,
    // Takes payments but doesn't run the billing.
    cashier: authStorage.hasAnyPermission("waterworks:Cashiering:Receive") && !authStorage.hasAnyPermission("waterworks:Bill Run:View", "waterworks:Location Settings:View"),
  });
  if (!to) return <Result status="info" title="Nothing to open yet" subTitle="Your role has no Water Works pages. Ask the owner or a location manager to give you access." />;
  return <Navigate to={to as never} replace />;
}

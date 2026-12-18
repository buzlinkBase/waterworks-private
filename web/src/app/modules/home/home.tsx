import { Alert, Card, Spin, Typography } from "antd";
import { CheckCircleOutlined } from "@ant-design/icons";
import { useCompanyDetails } from "@onepunch/core/company/use-company-details";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { GetStartedCard } from "./components/get-started-card";
import { LOCATION_LABEL } from "@/app/modules/location/constants/label.const";
import {
  SETUP_PERMISSION,
  SetupLocationCard,
} from "@/app/modules/location/components/setup-location-card";
import {
  useLocationStatus,
  useSetupLocation,
} from "@/app/modules/location/hooks/use-location-queries";
import { getSetupView } from "@/app/modules/location/utils/setup-view";

const { Paragraph, Title } = Typography;

export default function Home() {
  const { data: company } = useCompanyDetails();
  const { data: status, isLoading, isError, refetch } = useLocationStatus();
  const setup = useSetupLocation();
  const canSetUp = useHasPermission(SETUP_PERMISSION);

  if (isLoading) {
    return (
      <div className="flex h-64 items-center justify-center">
        <Spin />
      </div>
    );
  }

  if (isError || !status) {
    return (
      <Alert
        type="error"
        showIcon
        message={LOCATION_LABEL.STATUS_ERROR}
        action={<a onClick={() => void refetch()}>Retry</a>}
      />
    );
  }

  const view = getSetupView(status, canSetUp);

  return (
    <div className="flex flex-col gap-4">
      <Title level={3} className="m-0">
        {company?.name ?? "Home"}
      </Title>
      {view === "ready" ? (
        <>
          <Card className="max-w-3xl">
            <Title level={4} className="mt-0">
              <CheckCircleOutlined className="mr-2" />
              {LOCATION_LABEL.READY_TITLE}
            </Title>
            <Paragraph type="secondary" className="mb-0">
              {LOCATION_LABEL.READY_INTRO}
            </Paragraph>
          </Card>
          <GetStartedCard />
        </>
      ) : (
        <SetupLocationCard
          view={view}
          status={status}
          starting={setup.isPending}
          onSetup={() => setup.mutate()}
        />
      )}
    </div>
  );
}

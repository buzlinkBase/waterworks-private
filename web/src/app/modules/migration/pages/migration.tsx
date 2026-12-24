import { PageHeader } from "@/shared/components/page-header";
import { MigrationSteps } from "../components/migration-steps";

export default function Migration() {
  return (
    <>
      <PageHeader title="Migration" subtitle="Move your records into Water Works step by step. This stays in view until you declare it complete." />
      <MigrationSteps />
    </>
  );
}

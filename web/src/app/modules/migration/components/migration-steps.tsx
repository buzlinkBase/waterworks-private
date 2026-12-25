import { Alert, Button, Card, Modal, Spin, Steps, Tag, Typography } from "antd";
import { Link, useNavigate } from "@tanstack/react-router";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { formatDate } from "@/shared/utils/format";
import { ImportButton } from "@/app/modules/import/components/import-button";
import type { ImportKindId } from "@/app/modules/import/constants/import-kinds";
import { useMigration, useSetMigration, type MigrationStep } from "../hooks/use-migration";

const { Paragraph, Text } = Typography;

const STEPS: Record<string, { title: string; todo: string; open: string; path: string; unit: string; imports?: ImportKindId[] }> = {
  structure: { title: "Set up the places", todo: "Add the barangays, zones and routes your consumers are on.", open: "Structure", path: "/structure", unit: "route(s)", imports: ["structure"] },
  lists: { title: "Check the lists", todo: "Consumer classifications and meter brands. They fill the dropdowns of the import templates.", open: "Master data", path: "/master-data", unit: "classification(s)", imports: ["classifications", "meter-brands"] },
  rates: { title: "Set the rates", todo: "The tariff for each classification.", open: "Rates", path: "/rates", unit: "rate set(s)", imports: ["rates"] },
  charges: { title: "Set the charges", todo: "Surcharges, penalties and discount types, if you use them.", open: "Charges", path: "/charges", unit: "charge(s)", imports: ["surcharges", "penalties", "discounts"] },
  "payment-apps": { title: "Check the payment apps", todo: "GCash and other apps or centers where consumers pay you as a biller. Add the ones you use.", open: "Payment apps", path: "/master-data/payment-apps", unit: "payment app(s)" },
  consumers: { title: "Bring in your consumers", todo: "Their names, addresses, classifications and routes.", open: "Consumers", path: "/consumers", unit: "consumer(s)", imports: ["consumers"] },
  readings: { title: "Give every meter its last reading", todo: "The template already lists the consumers still without a meter. Fill in the meter number and last reading of each.", open: "Consumers", path: "/consumers", unit: "meter(s) in place", imports: ["consumer-meters"] },
  balances: { title: "Enter the unpaid balances", todo: "One total per consumer who owes (or has an advance). Skip if nobody does.", open: "Consumers", path: "/consumers", unit: "consumer(s) with a balance", imports: ["consumer-balances"] },
  installments: { title: "Enter the installments still being paid", todo: "Connection fees, repairs and promissory notes, with only the bills still left. Leave them out of the unpaid balances. Skip if nobody has one.", open: "Consumers", path: "/consumers", unit: "installment(s)", imports: ["consumer-installments"] },
  discounts: { title: "Enter the discounts already given", todo: "Seniors, PWD and others who already had a discount, so their first bill has it too. Skip if nobody does.", open: "Discount enrollments", path: "/discounts", unit: "discount(s) given", imports: ["consumer-discounts"] },
  deposits: { title: "Enter the deposits you hold", todo: "Deposits paid before you used Water Works and not yet given back. They are not charges. Skip if you hold none.", open: "Deposits", path: "/deposits", unit: "deposit(s)", imports: ["consumer-deposits"] },
  periods: { title: "Plan the first month", todo: "Add the first billing period and each zone's dates.", open: "Billing periods", path: "/periods", unit: "period(s)" },
};

/** The migration, one step at a time, until someone declares it complete. */
export function MigrationSteps() {
  const navigate = useNavigate();
  const { data, isLoading, isError, refetch } = useMigration();
  const set = useSetMigration();

  if (isLoading) return <div className="flex h-32 items-center justify-center"><Spin /></div>;
  if (isError || !data) return <Alert type="error" showIcon message="The migration steps could not be loaded." action={<a onClick={() => void refetch()}>Retry</a>} />;

  const completed = data.completedAt !== null;
  const unfinished = data.steps.filter((s) => s.required && !s.done);
  // The first step still to do; optional ones never hold the way.
  const current = data.steps.findIndex((s) => s.required && !s.done);

  const declare = () =>
    Modal.confirm({
      title: "Declare the migration complete?",
      content: unfinished.length > 0
        ? `Not finished yet: ${unfinished.map((s) => STEPS[s.key].title).join(", ")}. This page will no longer be shown.`
        : "This page will no longer be shown.",
      okText: "Yes, it is complete",
      onOk: () => set.mutateAsync("complete"),
    });

  // A finished step is one line: its name, what it holds, and a way back in.
  const title = (step: MigrationStep) => {
    const info = STEPS[step.key];
    return (
      <>
        {info.title}
        {!step.required && <Tag className="ml-2">Optional</Tag>}
        {step.done && <Text type="secondary" className="ml-2 text-sm">{step.count.toLocaleString()} {info.unit} · <Link to={info.path as never}>Open {info.open}</Link></Text>}
      </>
    );
  };

  const content = (step: MigrationStep, isCurrent: boolean) => {
    const info = STEPS[step.key];
    if (step.done) return null;
    return (
      <div className="pb-3">
        <Paragraph type="secondary" className="mb-1">{info.todo}</Paragraph>
        <Text>{step.count.toLocaleString()} {info.unit}</Text>
        {step.missing > 0 && <Text type="warning"> · {step.missing.toLocaleString()} consumer(s) still without a meter</Text>}
        <div className="mt-2 flex flex-wrap gap-2">
          {info.imports && <ImportButton size="small" kinds={info.imports} />}
          <Button size="small" type={isCurrent && !info.imports ? "primary" : "default"} onClick={() => void navigate({ to: info.path as never })}>Open {info.open}</Button>
        </div>
      </div>
    );
  };

  return (
    <Card>
      {completed && (
        <Alert className="mb-4!" type="success" showIcon message={`Declared complete on ${formatDate(data.completedAt!.slice(0, 10))} by ${data.completedBy}`} />
      )}
      <Steps
        orientation="vertical"
        current={current < 0 ? data.steps.length : current}
        items={data.steps.map((step, index) => ({
          status: step.done ? "finish" : index === current ? "process" : "wait",
          title: title(step),
          content: content(step, index === current),
        }))}
      />
      <PermissionGate permission="waterworks:Location Settings:Edit">
        {completed ? (
          <Button loading={set.isPending} onClick={() => set.mutate("reopen")}>Reopen the migration</Button>
        ) : (
          <>
            <Paragraph type="secondary">Check a few consumers' balances and last readings against your old records, then declare it.</Paragraph>
            <Button type="primary" loading={set.isPending} onClick={declare}>Declare migration complete</Button>
          </>
        )}
      </PermissionGate>
    </Card>
  );
}

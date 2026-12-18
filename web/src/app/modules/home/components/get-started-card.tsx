import { Card, List, Typography } from "antd";
import { CheckCircleFilled, RightOutlined } from "@ant-design/icons";
import { Link } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { useSetupChecklist } from "@/app/modules/location/hooks/use-checklist";

interface Step { title: string; description: string; to: "/structure" | "/master-data" | "/import" | "/consumers" | "/rates" | "/periods" | "/readings/entry" | "/billing/cycle" | "/cashiering/counter" | "/discounts" | "/penalties" | "/applications" | "/disconnections"; permission: string; key?: string }

const STEPS: Step[] = [
  { title: "Set up the places", description: "Add your barangays, zones and the routes meter readers walk.", to: "/structure", permission: "waterworks:Structure:View", key: "structure" },
  { title: "Check the lists", description: "Consumer classifications and meter brands. Rates will be set per classification.", to: "/master-data", permission: "waterworks:Master Data:View" },
  { title: "Bring in your consumers", description: "Import them with their meters and opening balances from a spreadsheet.", to: "/import", permission: "waterworks:Data Import:Run", key: "consumers" },
  { title: "Set the rates", description: "The tariff per classification, from the date it takes effect. Try it with a consumption before the first bill.", to: "/rates", permission: "waterworks:Rates:View", key: "rates" },
  { title: "Plan the month", description: "Add the billing period and set the reading, bill, due and penalty dates of each zone.", to: "/periods", permission: "waterworks:Billing Schedule:View", key: "periods" },
  { title: "Enter the readings", description: "Read each route, type the meters and press Enter. Warnings show as you type.", to: "/readings/entry", permission: "waterworks:Reading:Capture" },
  { title: "Make the bills", description: "See each zone's progress, make the bills, check the proof list, then post and print.", to: "/billing/cycle", permission: "waterworks:Bill Run:View" },
  { title: "Take payments", description: "Open your cash session, receive payments oldest bill first, and give the official receipt.", to: "/cashiering/counter", permission: "waterworks:Cashiering:Receive" },
  { title: "Late-payment penalty", description: "Turn on the penalty rule if this location charges one.", to: "/penalties", permission: "waterworks:Location Settings:View", key: "penalties" },
  { title: "Discounts", description: "Senior citizen, subsidy and other discount types.", to: "/discounts", permission: "waterworks:Discount:View", key: "discounts" },
  { title: "Connection fees", description: "Fees and deposits charged to new connections.", to: "/applications", permission: "waterworks:Service Application:View", key: "fees" },
  { title: "Disconnection rules", description: "Notice period, no-disconnect days and the reconnection fee.", to: "/disconnections", permission: "waterworks:Disconnection:View", key: "disconnection" },
  { title: "Look them over", description: "Search the consumers, open one to see its meter and ledger.", to: "/consumers", permission: "waterworks:Consumer:View" },
];

function StepItem({ step, index, done }: { step: Step; index: number; done: boolean | undefined }) {
  const allowed = useHasPermission(step.permission);
  if (!allowed) return null;
  return (
    <List.Item>
      <Link to={step.to} className="flex w-full items-center justify-between gap-4">
        <span>
          <Typography.Text strong>{index + 1}. {step.title}</Typography.Text>{done && <CheckCircleFilled className="ml-2" style={{ color: "#52c41a" }} />}
          <br />
          <Typography.Text type="secondary">{step.description}</Typography.Text>
        </span>
        <RightOutlined />
      </Link>
    </List.Item>
  );
}

/** What to do first in a location that has just been set up. */
export function GetStartedCard() {
  const { data: checklist } = useSetupChecklist();
  const doneOf = (key?: string) => (key ? checklist?.find((i) => i.key === key)?.done : undefined);
  const required = checklist?.filter((i) => i.required) ?? [];
  const left = required.filter((i) => !i.done).length;
  return (
    <Card title="Get started" className="max-w-3xl" extra={checklist && <Typography.Text type="secondary">{left === 0 ? "Ready to bill" : `${left} of ${required.length} required steps left`}</Typography.Text>}>
      <List itemLayout="horizontal" dataSource={STEPS} renderItem={(step, index) => <StepItem step={step} index={index} done={doneOf(step.key)} />} />
    </Card>
  );
}

import { useState } from "react";
import { Alert, Input, Modal, Radio, Spin, Table, Tag } from "antd";
import { EXCEPTION_LABEL } from "@/app/modules/billing/constants/label.const";
import { formatReading } from "@/shared/utils/format";
import { useLockPeriod, useUnbilled } from "../hooks/use-period-queries";
import type { PeriodDetail, UnbilledConsumer } from "../models/period.model";

interface Props { period: PeriodDetail; open: boolean; onClose: () => void }

/** Locks the month. When someone has no bill for it, says who and why, and asks for a reason first. */
export function LockMonthModal({ period, open, onClose }: Props) {
  const { data, isFetching, isError } = useUnbilled(period.id, open);
  const lock = useLockPeriod(period.id);
  const [reason, setReason] = useState("");
  const [carry, setCarry] = useState(true);
  const consumers = data?.consumers ?? [];
  const some = consumers.length > 0;
  const checking = isFetching || !data;

  return (
    <Modal
      open={open} title={`Lock ${period.name}`} okText={some ? "Lock anyway" : "Lock the month"} width={some ? 760 : undefined} onCancel={onClose}
      afterClose={() => { setReason(""); setCarry(true); }}
      okButtonProps={{ disabled: checking || (some && !reason.trim()), loading: lock.isPending }}
      onOk={async () => { await lock.mutateAsync({ reason: some ? reason.trim() : null, carryUnbilled: carry }); onClose(); }}
    >
      {isError ? <Alert type="error" showIcon message="The consumers without a bill could not be checked. Close this and try again." />
        : checking ? <div className="flex h-24 items-center justify-center"><Spin /></div>
        : !some ? <p className="my-0">Everyone has a bill. After this, the month's schedule, readings and bills can't be changed unless it is reopened.</p>
        : (
          <div className="flex flex-col gap-4">
            <Alert type="warning" showIcon message={`${consumers.length} consumer${consumers.length === 1 ? " has" : "s have"} no bill for ${period.name}.`}
              description="Bill them first if you can: fix the cause, then make the bills again." />
            <Table<UnbilledConsumer>
              size="small" rowKey="consumerId" dataSource={consumers} pagination={{ pageSize: 5, hideOnSinglePage: true, showSizeChanger: false }} scroll={{ x: "max-content" }}
              columns={[
                { title: "Account", dataIndex: "accountNo" },
                { title: "Consumer", dataIndex: "consumerName" },
                { title: "Route", dataIndex: "routeName" },
                { title: "Why", dataIndex: "kind", render: (v: string) => <Tag color="red">{EXCEPTION_LABEL[v] ?? v}</Tag> },
                { title: "Read (m³)", dataIndex: "usage", align: "right", render: (v: number | null) => (v === null ? "—" : formatReading(v)) },
              ]}
            />
            {data.canCarry && (
              <div>
                <div className="mb-2">Water already read this month</div>
                <Radio.Group value={carry} onChange={(e) => setCarry(e.target.value as boolean)} options={[{ value: true, label: "Add it to their next bill" }, { value: false, label: "Don't charge it" }]} />
                <div className="mt-2 text-gray-500">Where the meter was not read, the next reading includes that water either way.</div>
              </div>
            )}
            {!data.canCarry && <p className="my-0">Water already read this month won't be charged. To add it to the next bill instead, switch that on in Settings, under Unbilled months.</p>}
            <div>
              <div className="mb-2">Reason</div>
              <Input.TextArea rows={2} maxLength={500} placeholder="Why lock the month before they are billed?" value={reason} onChange={(e) => setReason(e.target.value)} />
            </div>
          </div>
        )}
    </Modal>
  );
}

import { useState } from "react";
import { Alert, Card, DatePicker, Form, Input, InputNumber, Modal, Radio, Select, Switch, Typography } from "antd";
import { EditOutlined, PlusOutlined, PoweroffOutlined } from "@ant-design/icons";
import dayjs from "dayjs";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { RowActions } from "@/shared/components/row-actions";
import { ActiveTag } from "@/shared/components/active-tag";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useEarlyPayments, useSaveEarlyPayment } from "../hooks/use-charge-queries";
import type { EarlyPayment, EarlyPaymentRequest, EarlyPaymentTiming } from "../models/charge.model";
import { describeEarlyPayment, leadText, windowText } from "../utils/charge-summary";
import { errorText } from "./step-modal";

const EDIT = "waterworks:Location Settings:Edit";
const DATE = "YYYY-MM-DD";

const blank = (): EarlyPaymentRequest => ({
  name: "Early payment incentive", isEnabled: true, timing: "BeforeDueDate", lead: 5, method: "Percent", value: 2, maxAmount: null, classificationId: null,
  effectiveFrom: dayjs().format(DATE), effectiveTo: null,
});

const toRequest = (r: EarlyPayment): EarlyPaymentRequest => ({
  name: r.name, isEnabled: r.isEnabled, timing: r.timing, lead: r.lead, method: r.method, value: r.value, maxAmount: r.maxAmount,
  classificationId: r.classificationId, effectiveFrom: r.effectiveFrom, effectiveTo: r.effectiveTo,
});

/** Incentives for paying before the due date or months ahead, taken off the consumer's next bill. */
export function EarlyPaymentSection() {
  const currency = useCurrency();
  const { data, isLoading } = useEarlyPayments();
  const save = useSaveEarlyPayment();
  const [editing, setEditing] = useState<{ id?: string; body: EarlyPaymentRequest } | null>(null);

  return (
    <Card>
      <div className="mb-3 flex items-start justify-between gap-4">
        <Typography.Paragraph type="secondary" className="!mb-0 max-w-2xl">
          Rewards a bill paid in full before its due date, or months ahead. The incentive is credited when the payment is received, so the consumer's next bill is lower. If a bill fits several, it gets the one that gives the most.
        </Typography.Paragraph>
        <PermissionGate permission={EDIT}><Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing({ body: blank() })}>New incentive</Button></PermissionGate>
      </div>
      <FitTable<EarlyPayment> rowKey="id" size="small" loading={isLoading} dataSource={data ?? []} pagination={false}
        locale={{ emptyText: "No incentives. Paying early earns nothing." }}
        columns={[
          { title: "Name", dataIndex: "name" },
          { title: "Paid", key: "l", render: (_, r) => leadText(r) },
          { title: "Takes off", key: "v", render: (_, r) => (r.method === "Percent" ? `${r.value}% of water` : formatMoney(r.value, currency)) },
          { title: "At most", dataIndex: "maxAmount", render: (v: number | null) => (v ? formatMoney(v, currency) : "—") },
          { title: "For", dataIndex: "classificationName", render: (v: string | null) => v ?? "Every consumer" },
          { title: "Bills dated", key: "w", render: (_, r) => windowText(r.effectiveFrom, r.effectiveTo) },
          { title: "Status", dataIndex: "isEnabled", render: (v: boolean) => <ActiveTag active={v} /> },
          {
            title: "", key: "a", render: (_, r) => (
              <RowActions>
                <PermissionGate permission={EDIT}>
                  <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing({ id: r.id, body: toRequest(r) })} />
                  <IconAction title={r.isEnabled ? "Turn off" : "Turn on"} icon={<PoweroffOutlined />} write onClick={() => save.mutate({ id: r.id, body: { ...toRequest(r), isEnabled: !r.isEnabled } })} />
                </PermissionGate>
              </RowActions>
            ),
          },
        ]} />
      {editing && <EarlyPaymentModal key={editing.id ?? "new"} editing={editing} onClose={() => setEditing(null)} />}
    </Card>
  );
}

function EarlyPaymentModal({ editing, onClose }: { editing: { id?: string; body: EarlyPaymentRequest }; onClose: () => void }) {
  const currency = useCurrency();
  const { data: classifications } = useClassifications();
  const save = useSaveEarlyPayment();
  const [r, setR] = useState(editing.body);
  const set = (patch: Partial<EarlyPaymentRequest>) => setR((x) => ({ ...x, ...patch }));
  const ahead = r.timing === "MonthsAhead";
  const percent = r.method === "Percent";
  const ready = r.name.trim() !== "" && r.value > 0 && (!percent || r.value <= 100) && r.effectiveFrom !== null && (!ahead || r.lead >= 1);
  const error = errorText(save.error);

  return (
    <Modal open title={editing.id ? `Change ${editing.body.name}` : "New incentive"} okText="Save" width={640} onCancel={onClose} confirmLoading={save.isPending} okButtonProps={{ disabled: !ready }}
      onOk={async () => { await save.mutateAsync({ id: editing.id, body: { ...r, name: r.name.trim() } }); onClose(); }}>
      <Form layout="vertical">
        {error && <Alert className="mb-3" type="error" showIcon title={error} />}
        <Form.Item label="Name" extra="What the consumer reads on the bill."><Input maxLength={100} value={r.name} onChange={(e) => set({ name: e.target.value })} /></Form.Item>
        <Form.Item label="Reward paying">
          <Radio.Group optionType="button" value={r.timing} options={[{ value: "BeforeDueDate", label: "Before the due date" }, { value: "MonthsAhead", label: "Months ahead" }]}
            onChange={(e) => { const timing = e.target.value as EarlyPaymentTiming; set({ timing, lead: timing === "MonthsAhead" ? 1 : 5 }); }} />
        </Form.Item>
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label={ahead ? "Months before the due date" : "Days before the due date"} extra={ahead ? undefined : "0: on the due date still counts. A bill dated later than this can still be paid early on its bill date."}>
            <InputNumber className="w-full" min={ahead ? 1 : 0} max={ahead ? 24 : 60} precision={0} value={r.lead} onChange={(v) => set({ lead: v ?? (ahead ? 1 : 0) })} />
          </Form.Item>
          <Form.Item label="Who gets it" extra="Leave empty for every consumer.">
            <Select allowClear placeholder="Every consumer" value={r.classificationId ?? undefined} onChange={(v) => set({ classificationId: v ?? null })} options={(classifications ?? []).map((c) => ({ value: c.id, label: c.name }))} />
          </Form.Item>
        </div>
        <Form.Item label="The incentive is">
          <Radio.Group optionType="button" value={r.method} onChange={(e) => set({ method: e.target.value })} options={[{ value: "Percent", label: "A percentage of the water charge" }, { value: "Flat", label: "A fixed amount" }]} />
        </Form.Item>
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label={percent ? "Percent" : "Amount"}><InputNumber className="w-full" min={0} max={percent ? 100 : undefined} precision={2} value={r.value} onChange={(v) => set({ value: v ?? 0 })} /></Form.Item>
          <Form.Item label="At most" extra="For each bill paid early. Empty: no limit."><InputNumber className="w-full" min={0.01} precision={2} value={r.maxAmount} onChange={(v) => set({ maxAmount: v })} /></Form.Item>
          <Form.Item label="For bills dated from" extra="Earlier bills earn nothing.">
            <DatePicker className="w-full" allowClear={false} value={r.effectiveFrom ? dayjs(r.effectiveFrom) : null} onChange={(d) => set({ effectiveFrom: d ? d.format(DATE) : null })} />
          </Form.Item>
          <Form.Item label="Until" extra="Empty: until you change it.">
            <DatePicker className="w-full" value={r.effectiveTo ? dayjs(r.effectiveTo) : null} onChange={(d) => set({ effectiveTo: d ? d.format(DATE) : null })} />
          </Form.Item>
        </div>
        <Form.Item label="Give this incentive"><Switch checked={r.isEnabled} onChange={(v) => set({ isEnabled: v })} /></Form.Item>
        <Alert type="info" showIcon title={describeEarlyPayment(r, currency)} />
      </Form>
    </Modal>
  );
}

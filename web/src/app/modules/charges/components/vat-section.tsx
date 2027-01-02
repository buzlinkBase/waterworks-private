import { useState } from "react";
import { Alert, Card, Form, InputNumber, Radio, Spin, Switch, Typography } from "antd";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useSaveSurcharge, useSurcharges } from "../hooks/use-charge-queries";
import type { Surcharge, SurchargeRequest } from "../models/charge.model";
import { errorText } from "./step-modal";
import { toRequest } from "./surcharge-section";
import { TryBill } from "./try-bill";

const EDIT = "waterworks:Rates:Edit";

/** The location's E-VAT: on or off, the rate, and what it is taken from. Who doesn't pay it is set on the discount or the consumer. */
export function VatSection() {
  const { data, isLoading, error } = useSurcharges();
  if (isLoading) return <div className="flex h-40 items-center justify-center"><Spin /></div>;
  if (error) return <Alert type="error" showIcon message={errorText(error)} />;
  const vat = data?.find((s) => s.isVat);
  if (!vat) return <Alert type="warning" showIcon message="This location has no E-VAT yet. It is added when the location is set up." />;
  return <VatForm key={vat.id} vat={vat} />;
}

function VatForm({ vat }: { vat: Surcharge }) {
  const save = useSaveSurcharge();
  const canEdit = useHasPermission(EDIT);
  const [v, setV] = useState<SurchargeRequest>(toRequest(vat));
  const [saved, setSaved] = useState(false);
  const set = (patch: Partial<SurchargeRequest>) => { setV((x) => ({ ...x, ...patch })); setSaved(false); };
  const changed = v.isActive !== vat.isActive || v.amount !== vat.amount || v.base !== vat.base;

  return (
    <div className="grid gap-4 lg:grid-cols-2">
      <Card>
        <Form layout="vertical" disabled={!canEdit}>
          <Form.Item label="Charge E-VAT" extra="Turn it off if this location is VAT exempt as a whole, such as a local water district.">
            <Switch checked={v.isActive} onChange={(isActive) => set({ isActive })} />
          </Form.Item>
          <Form.Item label="Rate (%)">
            <InputNumber className="w-32" min={0} max={100} precision={2} value={v.amount} disabled={!canEdit || !v.isActive} onChange={(amount) => set({ amount: amount ?? 0 })} />
          </Form.Item>
          <Form.Item label="Taken from" extra="It is added on top of the water rate.">
            <Radio.Group value={v.base} disabled={!canEdit || !v.isActive} onChange={(e) => set({ base: e.target.value })}
              options={[{ value: "NetWater", label: "The water charge after discounts" }, { value: "Water", label: "The water charge before discounts" }]} />
          </Form.Item>
        </Form>
        <Alert className="mb-4" type="info" showIcon message="Every consumer pays E-VAT, unless a discount or the consumer is exempt."
          description="To leave out everyone given a discount, such as seniors, turn on No E-VAT on that discount type. To leave out one consumer for good, edit the consumer and tick Exempt from VAT." />
        {save.error && <Alert className="mb-3" type="error" showIcon message={errorText(save.error)} />}
        {saved && <Alert className="mb-3" type="success" showIcon message="Saved. Make the month's bills again to use it in drafts; posted bills don't change." />}
        <PermissionGate permission={EDIT}>
          <Button type="primary" loading={save.isPending} disabled={!changed || v.amount <= 0} onClick={() => save.mutate({ id: vat.id, body: v }, { onSuccess: () => setSaved(true) })}>Save</Button>
        </PermissionGate>
      </Card>
      <Card>
        {v.isActive && v.amount > 0
          ? <TryBill editingId={vat.id} draftSurcharge={v} discountsOptional />
          : <Typography.Text type="secondary">{v.isActive ? "Enter a rate to try a bill." : "Bills are made without E-VAT."}</Typography.Text>}
      </Card>
    </div>
  );
}

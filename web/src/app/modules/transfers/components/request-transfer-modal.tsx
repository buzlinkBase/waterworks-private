import { useEffect, useMemo, useState } from "react";
import { Alert, Checkbox, DatePicker, Form, Input, InputNumber, Modal, Radio, Select } from "antd";
import dayjs from "dayjs";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { useConsumer } from "@/app/modules/consumers/hooks/use-consumer-queries";
import { AddRoute } from "@/app/modules/structure/components/add-config";
import { useRoutes } from "@/app/modules/structure/hooks/use-structure-queries";
import { WithAdd } from "@/shared/components/with-add";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useRequestTransfer, useTransferCheck, useTransferRules } from "../hooks/use-transfer-queries";
import type { TransferKind } from "../models/transfer.model";
import { finishedLines, type ChargeDraft } from "../utils/charge-draft";
import { ChargeLines } from "./charge-lines";
import { DocumentChecks } from "./document-checks";

interface Props {
  open: boolean;
  /** The consumer to move, when it is started from their page. */
  startWith?: string;
  onClose: () => void;
}

/** Take a request to move a connection. The location's rules decide what is asked here and which steps follow. */
export function RequestTransferModal({ open, startWith, onClose }: Props) {
  const currency = useCurrency();
  const request = useRequestTransfer();
  const { data: rules } = useTransferRules();
  const { data: routes } = useRoutes();
  const [consumerId, setConsumerId] = useState<string | null>(null);
  const [kind, setKind] = useState<TransferKind>("NewSite");
  const [address, setAddress] = useState("");
  const [routeId, setRouteId] = useState<string | null>(null);
  const [lat, setLat] = useState<number | null>(null);
  const [lng, setLng] = useState<number | null>(null);
  const [reason, setReason] = useState("");
  const [appliedBy, setAppliedBy] = useState("");
  const [wantedOn, setWantedOn] = useState<dayjs.Dayjs | null>(null);
  const [documents, setDocuments] = useState<string[]>([]);
  const [charges, setCharges] = useState<ChargeDraft[]>([]);
  const [excepted, setExcepted] = useState(false);
  const [exception, setException] = useState("");
  const { data: consumer } = useConsumer(open ? (consumerId ?? undefined) : undefined);
  const { data: check } = useTransferCheck(open ? consumerId : null);
  const routeOptions = useMemo(() => (routes ?? []).filter((r) => r.isActive).map((r) => ({ value: r.id, label: `${r.barangayName} · ${r.zoneName} · ${r.name}` })), [routes]);

  useEffect(() => { if (open && startWith) setConsumerId(startWith); }, [open, startWith]);

  const reset = () => {
    setConsumerId(null); setKind("NewSite"); setAddress(""); setRouteId(null); setLat(null); setLng(null); setReason(""); setAppliedBy(""); setWantedOn(null);
    setDocuments([]); setCharges([]); setExcepted(false); setException("");
  };
  const newSite = kind === "NewSite";
  const lines = finishedLines(charges);
  const fee = rules ? (newSite ? rules.transferFee : rules.relocationFee) : 0;
  const owes = !!check && check.owed > 0;
  const ready = !!consumerId && !!check && !check.blocker && !!reason.trim() && lines !== null && (!newSite || (!!address.trim() && !!routeId)) && (lat === null) === (lng === null)
    && (!owes || !excepted || !!exception.trim());

  return (
    <Modal open={open} title="Move a connection" okText="Take the request" width={640} onCancel={onClose} afterClose={reset} destroyOnHidden
      okButtonProps={{ disabled: !ready, loading: request.isPending }}
      onOk={async () => {
        await request.mutateAsync({
          consumerId: consumerId!, kind, toAddress: newSite ? address.trim() : null, toRouteId: newSite ? routeId : null, toLatitude: lat, toLongitude: lng,
          reason: reason.trim(), appliedBy: appliedBy.trim() || null, wantedOn: wantedOn?.format("YYYY-MM-DD") ?? null, documents, charges: lines ?? [],
          unpaidException: owes && excepted ? exception.trim() : null,
        });
        onClose();
      }}>
      <Form layout="vertical">
        <Form.Item label="Consumer" required extra={consumer && `Now at ${consumer.address ?? "no address"}, route ${consumer.routeName}.`}>
          <ConsumerSelect className="w-full" value={consumerId} initialLabel={consumer ? `${consumer.accountNo} · ${consumer.name}` : undefined} onChange={setConsumerId} />
        </Form.Item>
        {check?.blocker && <Alert className="mb-4" type="error" showIcon message={check.blocker} />}
        {owes && !check.blocker && (
          <Alert className="mb-4" type="warning" showIcon message={`${formatMoney(check.owed, currency)} must be paid before the connection is moved.`}
            description={rules?.allowException ? (
              <>
                <Checkbox checked={excepted} onChange={(e) => setExcepted(e.target.checked)}>Ask to move it with this unpaid (needs approval)</Checkbox>
                {excepted && <Input className="mt-2" maxLength={300} placeholder="Why, for example: promissory note on file" value={exception} onChange={(e) => setException(e.target.value)} />}
              </>
            ) : "You can take the request now. The move waits for the payment."} />
        )}
        <Form.Item label="Moves to">
          <Radio.Group optionType="button" value={kind} onChange={(e) => setKind(e.target.value as TransferKind)}
            options={[{ value: "NewSite", label: "Another address" }, { value: "Relocation", label: "Elsewhere on the same property" }]} />
        </Form.Item>
        {newSite && (
          <>
            <Form.Item label="New address" required><Input maxLength={300} value={address} onChange={(e) => setAddress(e.target.value)} /></Form.Item>
            <Form.Item label="Route of the new address" required>
              <WithAdd add={<AddRoute onCreated={(id) => setRouteId(id)} />}>
                <Select showSearch optionFilterProp="label" value={routeId ?? undefined} onChange={setRouteId} options={routeOptions} />
              </WithAdd>
            </Form.Item>
          </>
        )}
        <Form.Item label="Reason" required><Input maxLength={300} placeholder={newSite ? "Moving house" : "Meter goes to the front gate"} value={reason} onChange={(e) => setReason(e.target.value)} /></Form.Item>
        <div className="grid gap-x-3 sm:grid-cols-2">
          <Form.Item label="Applied by" extra="If not the consumer."><Input maxLength={200} value={appliedBy} onChange={(e) => setAppliedBy(e.target.value)} /></Form.Item>
          <Form.Item label="Not before" extra="Leave empty for any day."><DatePicker className="w-full" value={wantedOn} onChange={setWantedOn} disabledDate={(d) => d.isBefore(dayjs(), "day")} /></Form.Item>
          <Form.Item label="Latitude"><InputNumber className="w-full!" min={-90} max={90} precision={6} value={lat} onChange={setLat} /></Form.Item>
          <Form.Item label="Longitude"><InputNumber className="w-full!" min={-180} max={180} precision={6} value={lng} onChange={setLng} /></Form.Item>
        </div>
        {rules && rules.documents.length > 0 && (
          <Form.Item label="Documents received" extra={rules.documentsRequired ? "All of them must be on file before the transfer is approved. You can tick them later." : undefined}>
            <DocumentChecks asked={rules.documents} value={documents} onChange={setDocuments} />
          </Form.Item>
        )}
        <Form.Item label="Charges" extra={`${fee > 0 ? `The standard fee of ${formatMoney(fee, currency)} is added by itself. ` : ""}Materials and permits can also be added at the inspection.`}>
          <ChargeLines value={charges} onChange={setCharges} />
        </Form.Item>
      </Form>
    </Modal>
  );
}

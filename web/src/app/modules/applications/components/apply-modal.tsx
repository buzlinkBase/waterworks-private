import { useEffect, useMemo, useRef, useState } from "react";
import { Checkbox, Form, Input, Modal, Select } from "antd";
import { z } from "zod";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { useLoadConsumer } from "@/app/modules/consumers/hooks/use-consumer-queries";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { useRoutes } from "@/app/modules/structure/hooks/use-structure-queries";
import { AddClassification } from "@/app/modules/master-data/components/add-config";
import { AddRoute } from "@/app/modules/structure/components/add-config";
import { AfterConsumerSelect } from "@/app/modules/structure/components/after-consumer-select";
import { WithAdd } from "@/shared/components/with-add";
import { useApply } from "../hooks/use-application-queries";

interface Props {
  open: boolean;
  /** The applicant's own account, when the application is started from it. */
  existingConsumerId?: string;
  onClose: () => void;
}

/** Take an application for a new connection. The fees come from the fee schedule. */
export function ApplyModal({ open, existingConsumerId, onClose }: Props) {
  const apply = useApply();
  const { data: classifications } = useClassifications();
  const { data: routes } = useRoutes();
  const [name, setName] = useState("");
  const [address, setAddress] = useState("");
  const [contact, setContact] = useState("");
  const [email, setEmail] = useState("");
  const [classificationId, setClassificationId] = useState<string | null>(null);
  const [routeId, setRouteId] = useState<string | null>(null);
  const [afterId, setAfterId] = useState<string | null>(null);
  const [size, setSize] = useState("");
  const [notes, setNotes] = useState("");
  const [vatExempt, setVatExempt] = useState(false);
  const emailOk = !email.trim() || z.email().safeParse(email.trim()).success;
  const routeOptions = useMemo(() => (routes ?? []).filter((r) => r.isActive).map((r) => ({ value: r.id, label: `${r.barangayName} · ${r.zoneName} · ${r.name}` })), [routes]);

  const [existingId, setExistingId] = useState<string | null>(null);
  const [existingLabel, setExistingLabel] = useState<string>();
  const loadConsumer = useLoadConsumer();
  const chosen = useRef<string | null>(null);

  const chooseExisting = async (id: string | null) => {
    chosen.current = id;
    setExistingId(id);
    if (!id) return;
    const consumer = await loadConsumer(id);
    // Another was chosen, or the dialog closed, while this one loaded.
    if (chosen.current !== id) return;
    // What is the owner's carries over. The address, route and class are the new connection's own.
    setExistingLabel(`${consumer.accountNo} · ${consumer.name}`);
    setName(consumer.name); setContact(consumer.contactNo ?? ""); setEmail(consumer.email ?? "");
  };

  // Only when it opens: after that the choice is the person's.
  useEffect(() => {
    if (open && existingConsumerId) void chooseExisting(existingConsumerId);
  }, [open, existingConsumerId]);

  // A neighbor belongs to one route.
  const chooseRoute = (id: string) => { setRouteId(id); setAfterId(null); };

  const reset = () => { chosen.current = null; setExistingId(null); setExistingLabel(undefined); setName(""); setAddress(""); setContact(""); setEmail(""); setClassificationId(null); setRouteId(null); setAfterId(null); setSize(""); setNotes(""); setVatExempt(false); };
  return (
    <Modal open={open} title="New connection application" okText="Take application" onCancel={onClose} afterClose={reset} destroyOnHidden
      okButtonProps={{ disabled: !name.trim() || !emailOk || !classificationId || !routeId, loading: apply.isPending }}
      onOk={async () => {
        await apply.mutateAsync({
          applicantName: name.trim(), address: address.trim() || null, contactNo: contact.trim() || null, email: email.trim() || null,
          classificationId: classificationId!, routeId: routeId!, requestedMeterSize: size.trim() || null, notes: notes.trim() || null,
          existingConsumerId: existingId, afterConsumerId: afterId, vatExempt,
        });
        onClose();
      }}>
      <Form layout="vertical">
        <PermissionGate permission="waterworks:Consumer:View">
          <Form.Item label="Existing consumer (optional)" extra="If the applicant already has an account. The name and contact details are copied, and the new account is linked to it on approval.">
            <ConsumerSelect className="w-full" value={existingId} initialLabel={existingLabel} onChange={(id) => void chooseExisting(id)} />
          </Form.Item>
        </PermissionGate>
        <Form.Item label="Applicant's name"><Input value={name} onChange={(e) => setName(e.target.value)} maxLength={200} /></Form.Item>
        <Form.Item label="Address of the connection"><Input value={address} onChange={(e) => setAddress(e.target.value)} maxLength={300} /></Form.Item>
        <div className="grid gap-3 sm:grid-cols-2">
          <Form.Item label="Contact number"><Input value={contact} onChange={(e) => setContact(e.target.value)} maxLength={50} /></Form.Item>
          <Form.Item label="Email" validateStatus={emailOk ? undefined : "error"} help={emailOk ? undefined : "Not a valid email"}><Input value={email} onChange={(e) => setEmail(e.target.value)} maxLength={200} /></Form.Item>
          <Form.Item label="Classification">
            <WithAdd add={<AddClassification onCreated={setClassificationId} />}>
              <Select value={classificationId ?? undefined} onChange={setClassificationId} options={(classifications ?? []).filter((c) => c.isActive).map((c) => ({ value: c.id, label: c.name }))} />
            </WithAdd>
          </Form.Item>
          <Form.Item label="Meter size"><Input value={size} onChange={(e) => setSize(e.target.value)} maxLength={32} placeholder="1/2" /></Form.Item>
        </div>
        <Form.Item label="Route (where the connection will be read)">
          <WithAdd add={<AddRoute onCreated={chooseRoute} />}>
            <Select showSearch optionFilterProp="label" value={routeId ?? undefined} onChange={chooseRoute} options={routeOptions} />
          </WithAdd>
        </Form.Item>
        <PermissionGate permission="waterworks:Consumer:View">
          <Form.Item label="After which consumer (optional)" extra="The neighbor the meter reader visits just before this one. Leave blank to put it last.">
            <AfterConsumerSelect routeId={routeId} value={afterId} onChange={setAfterId} />
          </Form.Item>
        </PermissionGate>
        <Form.Item extra="For an applicant who never pays E-VAT. For a senior or PWD, leave it off and apply for the discount: E-VAT then follows the discount.">
          <Checkbox checked={vatExempt} onChange={(e) => setVatExempt(e.target.checked)}>Exempt from VAT</Checkbox>
        </Form.Item>
        <Form.Item label="Note"><Input.TextArea rows={2} maxLength={1000} value={notes} onChange={(e) => setNotes(e.target.value)} /></Form.Item>
      </Form>
    </Modal>
  );
}

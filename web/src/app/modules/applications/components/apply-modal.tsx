import { useMemo, useState } from "react";
import { Form, Input, Modal, Select } from "antd";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { useRoutes } from "@/app/modules/structure/hooks/use-structure-queries";
import { AddClassification } from "@/app/modules/master-data/components/add-config";
import { AddRoute } from "@/app/modules/structure/components/add-config";
import { WithAdd } from "@/shared/components/with-add";
import { useApply } from "../hooks/use-application-queries";

/** Take an application for a new connection. The fees come from the fee schedule. */
export function ApplyModal({ open, onClose }: { open: boolean; onClose: () => void }) {
  const apply = useApply();
  const { data: classifications } = useClassifications();
  const { data: routes } = useRoutes();
  const [name, setName] = useState("");
  const [address, setAddress] = useState("");
  const [contact, setContact] = useState("");
  const [email, setEmail] = useState("");
  const [classificationId, setClassificationId] = useState<string | null>(null);
  const [routeId, setRouteId] = useState<string | null>(null);
  const [size, setSize] = useState("");
  const [notes, setNotes] = useState("");
  const routeOptions = useMemo(() => (routes ?? []).filter((r) => r.isActive).map((r) => ({ value: r.id, label: `${r.barangayName} · ${r.zoneName} · ${r.name}` })), [routes]);

  const reset = () => { setName(""); setAddress(""); setContact(""); setEmail(""); setClassificationId(null); setRouteId(null); setSize(""); setNotes(""); };
  return (
    <Modal open={open} title="New connection application" okText="Take application" onCancel={onClose} afterClose={reset} destroyOnHidden
      okButtonProps={{ disabled: !name.trim() || !classificationId || !routeId, loading: apply.isPending }}
      onOk={async () => {
        await apply.mutateAsync({
          applicantName: name.trim(), address: address.trim() || null, contactNo: contact.trim() || null, email: email.trim() || null,
          classificationId: classificationId!, routeId: routeId!, requestedMeterSize: size.trim() || null, notes: notes.trim() || null,
        });
        onClose();
      }}>
      <Form layout="vertical">
        <Form.Item label="Applicant's name"><Input value={name} onChange={(e) => setName(e.target.value)} maxLength={200} /></Form.Item>
        <Form.Item label="Address of the connection"><Input value={address} onChange={(e) => setAddress(e.target.value)} maxLength={300} /></Form.Item>
        <div className="grid gap-3 sm:grid-cols-2">
          <Form.Item label="Contact number"><Input value={contact} onChange={(e) => setContact(e.target.value)} maxLength={50} /></Form.Item>
          <Form.Item label="Email"><Input value={email} onChange={(e) => setEmail(e.target.value)} maxLength={200} /></Form.Item>
          <Form.Item label="Classification">
            <WithAdd add={<AddClassification onCreated={setClassificationId} />}>
              <Select value={classificationId ?? undefined} onChange={setClassificationId} options={(classifications ?? []).filter((c) => c.isActive).map((c) => ({ value: c.id, label: c.name }))} />
            </WithAdd>
          </Form.Item>
          <Form.Item label="Meter size"><Input value={size} onChange={(e) => setSize(e.target.value)} maxLength={32} placeholder="1/2" /></Form.Item>
        </div>
        <Form.Item label="Route (where the connection will be read)">
          <WithAdd add={<AddRoute onCreated={(id) => setRouteId(id)} />}>
            <Select showSearch optionFilterProp="label" value={routeId ?? undefined} onChange={setRouteId} options={routeOptions} />
          </WithAdd>
        </Form.Item>
        <Form.Item label="Note"><Input.TextArea rows={2} maxLength={1000} value={notes} onChange={(e) => setNotes(e.target.value)} /></Form.Item>
      </Form>
    </Modal>
  );
}

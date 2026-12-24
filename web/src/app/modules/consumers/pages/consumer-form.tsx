import { useMemo, useState } from "react";
import { Alert, Button, Card, Col, Divider, Form, Row, Select, Spin, Typography } from "antd";
import { useNavigate, useParams } from "@tanstack/react-router";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { zodResolver } from "@hookform/resolvers/zod";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { PageHeader } from "@/shared/components/page-header";
import { DateField, NumberField, SelectField, SwitchField, TextAreaField, TextField } from "@/shared/components/form-fields";
import { WithAdd } from "@/shared/components/with-add";
import { AddClassification, AddMeterBrand } from "@/app/modules/master-data/components/add-config";
import { AddBarangay, AddRoute, AddZone } from "@/app/modules/structure/components/add-config";
import { useClassifications, useMeterBrands } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { useBarangays, useRoutes, useZones } from "@/app/modules/structure/hooks/use-structure-queries";
import { useConsumer, useSaveConsumer } from "../hooks/use-consumer-queries";
import type { ConsumerDetail } from "../models/consumer.model";

const optionalText = (max: number) => z.string().trim().max(max, `At most ${max} characters`).nullable().optional();

const schema = z.object({
  accountNo: z.string().trim().max(32, "At most 32 characters").nullable().optional(),
  name: z.string().trim().min(1, "Name is required").max(200, "At most 200 characters"),
  classificationId: z.string({ error: "Choose the classification" }).min(1, "Choose the classification"),
  routeId: z.string({ error: "Choose the route" }).min(1, "Choose the route"),
  sequence: z.number().int("Whole number").min(0).nullable().optional(),
  address: optionalText(300),
  contactNo: optionalText(50),
  email: z.union([z.literal(""), z.string().trim().email("Not a valid email").max(200)]).nullable().optional(),
  careOf: optionalText(200),
  latitude: z.number().min(-90, "Between -90 and 90").max(90, "Between -90 and 90").nullable().optional(),
  longitude: z.number().min(-180, "Between -180 and 180").max(180, "Between -180 and 180").nullable().optional(),
  notes: optionalText(1000),
  penaltyExempt: z.boolean(),
  vatExempt: z.boolean(),
  flatRateAmount: z.number().positive("More than 0").nullable().optional(),
  meterNo: optionalText(50),
  brandId: z.string().nullable().optional(),
  meterSize: optionalText(16),
  lastReading: z.number().min(0, "Can't be negative").nullable().optional(),
  lastReadingDate: z.string().nullable().optional(),
  balance: z.number().nullable().optional(),
  balanceDate: z.string().nullable().optional(),
}).superRefine((v, ctx) => {
  if (!v.meterNo?.trim() && (v.lastReading != null || v.brandId || v.meterSize?.trim()))
    ctx.addIssue({ code: "custom", path: ["meterNo"], message: "Enter the meter number" });
  if (v.balance && !v.balanceDate) ctx.addIssue({ code: "custom", path: ["balanceDate"], message: "Choose the date" });
});
type FormValues = z.infer<typeof schema>;

const BLANK: FormValues = {
  accountNo: null, name: "", classificationId: "", routeId: "", sequence: null,
  address: null, contactNo: null, email: null, careOf: null, latitude: null, longitude: null, notes: null, penaltyExempt: false, vatExempt: false, flatRateAmount: null,
  meterNo: null, brandId: null, meterSize: null, lastReading: null, lastReadingDate: null, balance: null, balanceDate: null,
};

const valuesOf = (c: ConsumerDetail): FormValues => ({
  accountNo: c.accountNo, name: c.name, classificationId: c.classificationId, routeId: c.routeId, sequence: c.sequence,
  address: c.address, contactNo: c.contactNo, email: c.email, careOf: c.careOf, latitude: c.latitude, longitude: c.longitude, notes: c.notes, penaltyExempt: c.penaltyExempt, vatExempt: c.vatExempt, flatRateAmount: c.flatRateAmount,
});

export default function ConsumerForm() {
  const { id } = useParams({ strict: false }) as { id?: string };
  const { data: existing, isLoading } = useConsumer(id);
  if (id && isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  // Mounted only once the consumer is known, so the form starts from the saved values.
  return <ConsumerFormBody key={existing?.id ?? "new"} consumer={id ? existing : undefined} />;
}

function ConsumerFormBody({ consumer }: { consumer: ConsumerDetail | undefined }) {
  const navigate = useNavigate();
  const save = useSaveConsumer(consumer?.id);
  const { data: classifications } = useClassifications();
  const { data: barangays } = useBarangays();
  const { data: brands } = useMeterBrands();
  const [barangayId, setBarangayId] = useState<string | undefined>(consumer?.barangayId);
  const [zoneId, setZoneId] = useState<string | undefined>(consumer?.zoneId);
  const { data: zones } = useZones(barangayId);
  const { data: routes } = useRoutes(zoneId);
  const { control, handleSubmit, setValue, formState } = useForm<FormValues>({
    resolver: zodResolver(schema),
    defaultValues: consumer ? valuesOf(consumer) : BLANK,
  });

  const classificationOptions = useMemo(
    () => (classifications ?? []).filter((c) => c.isActive || c.id === consumer?.classificationId).map((c) => ({ value: c.id, label: c.name })),
    [classifications, consumer],
  );
  const routeOptions = useMemo(
    () => (routes ?? []).filter((r) => r.isActive || r.id === consumer?.routeId).map((r) => ({ value: r.id, label: r.name })),
    [routes, consumer],
  );
  const noStructure = barangays !== undefined && barangays.length === 0;
  const pickBarangay = (id: string) => { setBarangayId(id); setZoneId(undefined); setValue("routeId", "", { shouldValidate: false }); };
  const pickZone = (id: string) => { setZoneId(id); setValue("routeId", "", { shouldValidate: false }); };

  const submit = handleSubmit(async (values) => {
    const result = await save.mutateAsync({
      accountNo: values.accountNo || null,
      name: values.name,
      classificationId: values.classificationId,
      routeId: values.routeId,
      sequence: values.sequence || null,
      address: values.address || null,
      contactNo: values.contactNo || null,
      email: values.email || null,
      careOf: values.careOf || null,
      latitude: values.latitude ?? null,
      longitude: values.longitude ?? null,
      notes: values.notes || null,
      penaltyExempt: values.penaltyExempt,
      vatExempt: values.vatExempt,
      flatRateAmount: values.flatRateAmount ?? null,
      opening: !consumer && (values.meterNo || values.balance)
        ? {
            meterNo: values.meterNo || null,
            brandId: values.brandId ?? null,
            meterSize: values.meterSize || null,
            lastReading: values.lastReading ?? null,
            lastReadingDate: values.lastReadingDate ?? null,
            balance: values.balance || null,
            balanceDate: values.balanceDate ?? null,
          }
        : null,
    });
    await navigate({ to: "/consumers/$id", params: { id: result.id } });
  });

  return (
    <>
      <PageHeader title={consumer ? `Edit ${consumer.name}` : "New consumer"} subtitle={consumer ? `Account ${consumer.accountNo}` : undefined} />
      {noStructure && (
        <Alert type="warning" showIcon className="mb-4" message="Add a barangay, zone and route under Structure first: every consumer belongs to a route." />
      )}
      <Card>
        <Form layout="vertical" onFinish={() => void submit()}>
          <Row gutter={16}>
            <Col xs={24} md={8}>
              <TextField control={control} name="accountNo" label="Account number" maxLength={32}
                hint={consumer ? undefined : "Leave blank to number it automatically."} />
            </Col>
            <Col xs={24} md={16}>
              <TextField control={control} name="name" label="Name" required maxLength={200} />
            </Col>
            <Col xs={24} md={8}>
              <SelectField control={control} name="classificationId" label="Classification" required options={classificationOptions} placeholder="Choose"
                renderAdd={(choose) => <AddClassification onCreated={choose} />} />
            </Col>
            <Col xs={24} md={16}>
              <TextField control={control} name="address" label="Address" maxLength={300} />
            </Col>
          </Row>

          <Row gutter={16}>
            <Col xs={24} md={6}>
              <Form.Item label="Barangay" required>
                <WithAdd add={<AddBarangay onCreated={pickBarangay} />}>
                  <Select
                    showSearch optionFilterProp="label" placeholder="Choose" value={barangayId}
                    options={(barangays ?? []).filter((b) => b.isActive || b.id === consumer?.barangayId).map((b) => ({ value: b.id, label: b.name }))}
                    onChange={pickBarangay}
                  />
                </WithAdd>
              </Form.Item>
            </Col>
            <Col xs={24} md={6}>
              <Form.Item label="Zone" required>
                <WithAdd add={<AddZone barangayId={barangayId} onCreated={(id, parent) => { setBarangayId(parent); pickZone(id); }} />}>
                  <Select
                    showSearch optionFilterProp="label" placeholder="Choose" value={zoneId} disabled={!barangayId}
                    options={(zones ?? []).filter((z) => z.isActive || z.id === consumer?.zoneId).map((z) => ({ value: z.id, label: z.name }))}
                    onChange={pickZone}
                  />
                </WithAdd>
              </Form.Item>
            </Col>
            <Col xs={24} md={8}>
              <SelectField control={control} name="routeId" label="Route" required options={routeOptions} placeholder="Choose" disabled={!zoneId}
                renderAdd={(choose) => <AddRoute zoneId={zoneId} onCreated={(id, parent) => { setZoneId(parent); choose(id); }} />} />
            </Col>
            <Col xs={24} md={4}>
              <NumberField control={control} name="sequence" label="Reading order" min={0} precision={0}
                hint="Blank: last on the route." />
            </Col>
          </Row>

          <Row gutter={16}>
            <Col xs={24} md={8}><TextField control={control} name="contactNo" label="Contact number" maxLength={50} /></Col>
            <Col xs={24} md={8}><TextField control={control} name="email" label="Email" maxLength={200} /></Col>
            <Col xs={24} md={8}><TextField control={control} name="careOf" label="Care of" maxLength={200} hint="Someone who receives the bill for them." /></Col>
            <Col xs={24} md={6}><NumberField control={control} name="latitude" label="Latitude" min={-90} max={90} precision={6} step={0.0001} /></Col>
            <Col xs={24} md={6}><NumberField control={control} name="longitude" label="Longitude" min={-180} max={180} precision={6} step={0.0001} /></Col>
            <Col xs={24} md={12}><SwitchField control={control} name="penaltyExempt" label="Late-payment penalty" checkedLabel="Exempt" uncheckedLabel="Charged" hint="Exempt consumers are never charged a penalty." /></Col>
            <Col xs={24} md={12}><SwitchField control={control} name="vatExempt" label="VAT" checkedLabel="Exempt" uncheckedLabel="Charged" hint="Every consumer is charged VAT unless exempt." /></Col>
            <Col xs={24} md={12}><NumberField control={control} name="flatRateAmount" label="Flat rate per month" min={0} precision={2} step={10} hint="For a consumer without a meter. Leave empty for a metered consumer: they are billed from readings." /></Col>
            <Col xs={24} md={12}><TextAreaField control={control} name="notes" label="Notes" rows={2} maxLength={1000} /></Col>
          </Row>

          {!consumer && (
            <>
              <PermissionGate permission="waterworks:Meter:Edit">
                <Divider titlePlacement="start">Meter and last reading</Divider>
                <Typography.Paragraph type="secondary">For a consumer you already serve. Leave empty if they have no meter yet.</Typography.Paragraph>
                <Row gutter={16}>
                  <Col xs={24} md={6}><TextField control={control} name="meterNo" label="Meter number" maxLength={50} /></Col>
                  <Col xs={24} md={6}>
                    <SelectField control={control} name="brandId" label="Meter brand" allowClear placeholder="Choose"
                      options={(brands ?? []).filter((b) => b.isActive).map((b) => ({ value: b.id, label: b.name }))}
                      renderAdd={(choose) => <AddMeterBrand onCreated={choose} />} />
                  </Col>
                  <Col xs={24} md={4}><TextField control={control} name="meterSize" label="Meter size" maxLength={16} /></Col>
                  <Col xs={24} md={4}><NumberField control={control} name="lastReading" label="Last reading" min={0} precision={3} /></Col>
                  <Col xs={24} md={4}><DateField control={control} name="lastReadingDate" label="Last reading date" hint="Blank: today." /></Col>
                </Row>
              </PermissionGate>
              <PermissionGate permission="waterworks:Data Import:Run">
                <Divider titlePlacement="start">Opening balance</Divider>
                <Row gutter={16}>
                  <Col xs={24} md={6}><NumberField control={control} name="balance" label="Unpaid balance" precision={2} step={10} hint="Negative for an advance. No penalty is added to it." /></Col>
                  <Col xs={24} md={6}><DateField control={control} name="balanceDate" label="Balance as of" /></Col>
                </Row>
              </PermissionGate>
            </>
          )}

          <div className="flex gap-2">
            <Button type="primary" htmlType="submit" loading={save.isPending || formState.isSubmitting}>Save</Button>
            <Button onClick={() => navigate({ to: consumer ? "/consumers/$id" : "/consumers", params: consumer ? { id: consumer.id } : undefined } as never)}>Cancel</Button>
          </div>
        </Form>
      </Card>
    </>
  );
}

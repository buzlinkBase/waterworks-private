import { lazy, Suspense, useEffect, useMemo, useRef, useState } from "react";
import { Alert, Form, Select, Spin } from "antd";
import { EnvironmentOutlined } from "@ant-design/icons";
import { useNavigate, useParams, useSearch } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { zodResolver } from "@hookform/resolvers/zod";
import { useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { PageHeader } from "@/shared/components/page-header";
import { CheckboxField, DateField, NumberField, SelectField, TextAreaField, TextField } from "@/shared/components/form-fields";
import { FormSection } from "@/shared/components/form-section";
import { WithAdd } from "@/shared/components/with-add";
import { useCurrency } from "@/shared/hooks/use-currency";
import { AddClassification, AddMeterBrand } from "@/app/modules/master-data/components/add-config";
import { AddBarangay, AddRoute, AddZone } from "@/app/modules/structure/components/add-config";
import { AfterConsumerSelect } from "@/app/modules/structure/components/after-consumer-select";
import { useClassifications, useMeterBrands } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { useBarangays, useRoutes, useZones } from "@/app/modules/structure/hooks/use-structure-queries";
import { useConsumer, useSaveConsumer } from "../hooks/use-consumer-queries";
import type { ConsumerDetail } from "../models/consumer.model";

// Loaded when opened: it brings the map library.
const LocationPicker = lazy(() => import("@/app/modules/map/components/location-picker"));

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
  noInterruptionEmails: z.boolean(),
  flatRateAmount: z.number().positive("More than 0").nullable().optional(),
  meterNo: optionalText(50),
  brandId: z.string().nullable().optional(),
  meterSize: optionalText(16),
  lastReading: z.number().min(0, "Can't be negative").nullable().optional(),
  lastReadingDate: z.string().nullable().optional(),
  balance: z.number().nullable().optional(),
  balanceDate: z.string().nullable().optional(),
}).superRefine((v, ctx) => {
  if (v.latitude != null && v.longitude == null) ctx.addIssue({ code: "custom", path: ["longitude"], message: "Enter the longitude too" });
  if (v.longitude != null && v.latitude == null) ctx.addIssue({ code: "custom", path: ["latitude"], message: "Enter the latitude too" });
  if (!v.meterNo?.trim() && (v.lastReading != null || v.brandId || v.meterSize?.trim()))
    ctx.addIssue({ code: "custom", path: ["meterNo"], message: "Enter the meter number" });
  if (v.balance && !v.balanceDate) ctx.addIssue({ code: "custom", path: ["balanceDate"], message: "Choose the date" });
});
type FormValues = z.infer<typeof schema>;

const BLANK: FormValues = {
  accountNo: null, name: "", classificationId: "", routeId: "", sequence: null,
  address: null, contactNo: null, email: null, careOf: null, latitude: null, longitude: null, notes: null, penaltyExempt: false, vatExempt: false, noInterruptionEmails: true, flatRateAmount: null,
  meterNo: null, brandId: null, meterSize: null, lastReading: null, lastReadingDate: null, balance: null, balanceDate: null,
};

const valuesOf = (c: ConsumerDetail): FormValues => ({
  accountNo: c.accountNo, name: c.name, classificationId: c.classificationId, routeId: c.routeId, sequence: c.sequence,
  address: c.address, contactNo: c.contactNo, email: c.email, careOf: c.careOf, latitude: c.latitude, longitude: c.longitude, notes: c.notes, penaltyExempt: c.penaltyExempt, vatExempt: c.vatExempt, noInterruptionEmails: c.noInterruptionEmails, flatRateAmount: c.flatRateAmount,
});

/** What is the owner's carries over. The address, route and class are each connection's own. */
const connectionOfValues = (c: ConsumerDetail): FormValues => ({ ...BLANK, name: c.name, contactNo: c.contactNo, email: c.email, careOf: c.careOf, noInterruptionEmails: c.noInterruptionEmails });

export default function ConsumerForm() {
  const { id } = useParams({ strict: false }) as { id?: string };
  // "Add another connection" on a consumer's page: a new account that starts from its owner's details.
  const { connectionOf } = useSearch({ strict: false }) as { connectionOf?: string };
  const ownerAccountId = id ? undefined : connectionOf;
  const { data: existing, isLoading } = useConsumer(id ?? ownerAccountId);
  if ((id || ownerAccountId) && isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  // Mounted only once the consumer is known, so the form starts from the saved values.
  return <ConsumerFormBody key={existing?.id ?? "new"} consumer={id ? existing : undefined} ownerAccount={ownerAccountId ? existing : undefined} />;
}

/** `ownerAccount`: an account of the same owner, which a new one is linked to and copies the name and contact from. */
function ConsumerFormBody({ consumer, ownerAccount }: { consumer: ConsumerDetail | undefined; ownerAccount: ConsumerDetail | undefined }) {
  const navigate = useNavigate();
  const currency = useCurrency();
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
    defaultValues: consumer ? valuesOf(consumer) : ownerAccount ? connectionOfValues(ownerAccount) : BLANK,
  });

  const [latitude, longitude] = useWatch({ control, name: ["latitude", "longitude"] });
  const routeId = useWatch({ control, name: "routeId" });
  const [picking, setPicking] = useState(false);
  /** The neighbor a new consumer is read after, kept with its route: on another route it no longer counts. */
  const [after, setAfter] = useState<{ routeId: string; id: string } | null>(null);
  const afterId = after && after.routeId === routeId ? after.id : null;
  const { submitCount } = formState;
  const tried = submitCount > 0;

  // Save stays in view at the foot, so what stopped it can be off screen: bring the first error up.
  const sections = useRef<HTMLDivElement>(null);
  useEffect(() => {
    if (submitCount > 0) sections.current?.querySelector(".ant-form-item-has-error")?.scrollIntoView({ behavior: "smooth", block: "center" });
  }, [submitCount]);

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
      noInterruptionEmails: values.noInterruptionEmails,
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
      connectionOfId: ownerAccount?.id ?? null,
      afterConsumerId: afterId,
    });
    await navigate({ to: "/consumers/$id", params: { id: result.id } });
  });

  return (
    <>
      <PageHeader title={consumer ? `Edit ${consumer.name}` : "New consumer"} subtitle={consumer ? `Account ${consumer.accountNo}` : undefined} />
      {ownerAccount && (
        <Alert type="info" showIcon className="mb-4!" message={`Another connection of ${ownerAccount.name}, linked to account ${ownerAccount.accountNo}`}
          description="It gets its own account number, meter and bills. Enter the address of this connection." />
      )}
      {noStructure && (
        <Alert type="warning" showIcon className="mb-4!" message="Add a barangay, zone and route under Structure first: every consumer belongs to a route." />
      )}
      <Form layout="vertical" onFinish={() => void submit()}>
        <div ref={sections} className="flex flex-col gap-4">
          <FormSection title="Consumer" description="Who the account is for. The classification sets the rate they pay.">
            <div className="sm:col-span-4">
              <TextField control={control} name="name" label="Name" required maxLength={200} />
            </div>
            <div className="sm:col-span-2">
              <TextField control={control} name="accountNo" label="Account number" maxLength={32}
                placeholder={consumer ? undefined : "Automatic"} hint={consumer ? undefined : "Leave blank to number it automatically."} />
            </div>
            <div className="sm:col-span-3">
              <SelectField control={control} name="classificationId" label="Classification" required options={classificationOptions} placeholder="Choose"
                renderAdd={(choose) => <AddClassification onCreated={choose} />} />
            </div>
          </FormSection>

          <FormSection title="Contact" description="How to reach them, and who receives the bill.">
            <div className="sm:col-span-3"><TextField control={control} name="contactNo" label="Contact number" maxLength={50} /></div>
            <div className="sm:col-span-3"><TextField control={control} name="email" label="Email" maxLength={200} /></div>
            <div className="sm:col-span-6">
              <CheckboxField control={control} name="noInterruptionEmails" text="No emails about water interruptions" description="Untick for a consumer who wants them." />
            </div>
            <div className="sm:col-span-6"><TextField control={control} name="careOf" label="Care of" maxLength={200} hint="Only if someone else receives the bill for them." /></div>
          </FormSection>

          <FormSection title="Location and route" description="Where the water is served, and when the meter reader gets there.">
            <div className="sm:col-span-6"><TextField control={control} name="address" label="Address" maxLength={300} /></div>
            <div className="sm:col-span-3">
              <Form.Item label="Barangay" required validateStatus={tried && !barangayId ? "error" : undefined} help={tried && !barangayId ? "Choose the barangay" : undefined}>
                <WithAdd add={<AddBarangay onCreated={pickBarangay} />}>
                  <Select
                    showSearch optionFilterProp="label" placeholder="Choose" value={barangayId}
                    options={(barangays ?? []).filter((b) => b.isActive || b.id === consumer?.barangayId).map((b) => ({ value: b.id, label: b.name }))}
                    onChange={pickBarangay}
                  />
                </WithAdd>
              </Form.Item>
            </div>
            <div className="sm:col-span-3">
              <Form.Item label="Zone" required validateStatus={tried && !zoneId ? "error" : undefined} help={tried && !zoneId ? "Choose the zone" : undefined}>
                <WithAdd add={<AddZone barangayId={barangayId} onCreated={(id, parent) => { setBarangayId(parent); pickZone(id); }} />}>
                  <Select
                    showSearch optionFilterProp="label" placeholder={barangayId ? "Choose" : "Choose a barangay first"} value={zoneId} disabled={!barangayId}
                    options={(zones ?? []).filter((z) => z.isActive || z.id === consumer?.zoneId).map((z) => ({ value: z.id, label: z.name }))}
                    onChange={pickZone}
                  />
                </WithAdd>
              </Form.Item>
            </div>
            <div className="sm:col-span-3">
              <SelectField control={control} name="routeId" label="Route" required options={routeOptions} placeholder={zoneId ? "Choose" : "Choose a zone first"} disabled={!zoneId}
                renderAdd={(choose) => <AddRoute zoneId={zoneId} onCreated={(id, parent) => { setZoneId(parent); choose(id); }} />} />
            </div>
            <div className="sm:col-span-3">
              {consumer ? (
                <NumberField control={control} name="sequence" label="Reading order" min={0} precision={0} placeholder="Last"
                  hint="Consumers are numbered 10, 20, 30: type 15 to put this one between the first two. Leave blank to keep their place." />
              ) : (
                <Form.Item label="After which consumer" extra="The neighbor the meter reader visits just before this one. Leave blank to put them last.">
                  <AfterConsumerSelect routeId={routeId} value={afterId} onChange={(id) => setAfter(id ? { routeId, id } : null)} />
                </Form.Item>
              )}
            </div>
            <div className="sm:col-span-3"><NumberField control={control} name="latitude" label="Latitude" min={-90} max={90} precision={6} stepper={false} placeholder="10.315700" /></div>
            <div className="sm:col-span-3"><NumberField control={control} name="longitude" label="Longitude" min={-180} max={180} precision={6} stepper={false} placeholder="123.885400" /></div>
            <div className="-mt-3 flex flex-wrap items-center gap-4 sm:col-span-6">
              <Button icon={<EnvironmentOutlined />} onClick={() => setPicking(true)}>Choose on the map</Button>
              {latitude != null && longitude != null && (
                <Button type="link" className="px-0!" icon={<EnvironmentOutlined />} target="_blank" rel="noreferrer"
                  href={`https://www.google.com/maps/search/?api=1&query=${latitude},${longitude}`}>
                  Check on Google Maps
                </Button>
              )}
            </div>
            {picking && (
              <Suspense fallback={null}>
                <LocationPicker title="Choose the location" routeId={routeId || undefined} consumerId={consumer?.id}
                  value={latitude != null && longitude != null ? [latitude, longitude] : null} onClose={() => setPicking(false)}
                  onPick={([lat, lng]) => {
                    setValue("latitude", lat, { shouldDirty: true });
                    setValue("longitude", lng, { shouldDirty: true, shouldValidate: true });
                  }} />
              </Suspense>
            )}
          </FormSection>

          <FormSection title="Billing" description="Only for consumers billed differently from the rest.">
            <div className="sm:col-span-3">
              <NumberField control={control} name="flatRateAmount" label="Flat rate per month" min={0} precision={2} step={10} prefix={currency} placeholder="None"
                hint="For a consumer without a meter. Leave blank to bill from readings." />
            </div>
            <div className="sm:col-span-3 sm:col-start-1">
              <CheckboxField control={control} name="vatExempt" text="Exempt from VAT" description="Their bills carry no VAT." />
            </div>
            <div className="sm:col-span-3">
              <CheckboxField control={control} name="penaltyExempt" text="Exempt from late-payment penalties" description="No penalty is added when they pay late." />
            </div>
          </FormSection>

          {!consumer && (
            <>
              <PermissionGate permission="waterworks:Meter:Edit">
                <FormSection title="Meter and last reading" description="For a consumer you already serve. Leave empty if they have no meter yet.">
                  <div className="sm:col-span-2"><TextField control={control} name="meterNo" label="Meter number" maxLength={50} /></div>
                  <div className="sm:col-span-2">
                    <SelectField control={control} name="brandId" label="Meter brand" allowClear placeholder="Choose"
                      options={(brands ?? []).filter((b) => b.isActive).map((b) => ({ value: b.id, label: b.name }))}
                      renderAdd={(choose) => <AddMeterBrand onCreated={choose} />} />
                  </div>
                  <div className="sm:col-span-2"><TextField control={control} name="meterSize" label="Meter size" maxLength={16} /></div>
                  <div className="sm:col-span-3"><NumberField control={control} name="lastReading" label="Last reading" min={0} precision={3} /></div>
                  <div className="sm:col-span-3"><DateField control={control} name="lastReadingDate" label="Last reading date" hint="Blank: today." /></div>
                </FormSection>
              </PermissionGate>
              <PermissionGate permission="waterworks:Data Import:Run">
                <FormSection title="Opening balance" description="What they already owed before their first bill here.">
                  <div className="sm:col-span-3"><NumberField control={control} name="balance" label="Unpaid balance" precision={2} step={10} prefix={currency} hint="Negative for an advance. No penalty is added to it." /></div>
                  <div className="sm:col-span-3"><DateField control={control} name="balanceDate" label="Balance as of" /></div>
                </FormSection>
              </PermissionGate>
            </>
          )}

          <FormSection title="Notes" description="Anything staff should know about this account.">
            <div className="sm:col-span-6"><TextAreaField control={control} name="notes" label="Notes" rows={3} maxLength={1000} /></div>
          </FormSection>
        </div>

        <div className="sticky bottom-0 z-10 -mx-1 mt-4 flex justify-end gap-2 border-t border-(--ant-color-border-secondary) bg-(--ant-color-bg-container) px-1 py-3">
          <Button onClick={() => navigate({ to: consumer ? "/consumers/$id" : "/consumers", params: consumer ? { id: consumer.id } : undefined } as never)}>Cancel</Button>
          <Button type="primary" htmlType="submit" loading={save.isPending || formState.isSubmitting}>{consumer ? "Save changes" : "Add consumer"}</Button>
        </div>
      </Form>
    </>
  );
}

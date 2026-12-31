import { useEffect, useMemo, useRef, useState } from "react";
import { Alert, Button, Card, Col, Form, Row, Spin, Typography, Upload } from "antd";
import { DownloadOutlined, PlusOutlined, UploadOutlined } from "@ant-design/icons";
import { useNavigate, useParams } from "@tanstack/react-router";
import { zodResolver } from "@hookform/resolvers/zod";
import { useFieldArray, useForm, useWatch } from "react-hook-form";
import { PageHeader } from "@/shared/components/page-header";
import { openFile } from "@/shared/utils/open-file";
import { IMPORT_KINDS } from "@/app/modules/import/constants/import-kinds";
import { importApi } from "@/app/modules/import/services/import.api";
import { readSpreadsheet } from "@/app/modules/import/utils/parse-file";
import { DateField, SelectField, SwitchField, TextField } from "@/shared/components/form-fields";
import { ConsumerSelect } from "@/app/modules/consumers/components/consumer-select";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { useBarangays, useRoutes, useZones } from "@/app/modules/structure/hooks/use-structure-queries";
import { RateCalculator } from "../components/rate-calculator";
import { PriceListEditor } from "../components/price-list-editor";
import { METHOD_HELP, METHOD_LABEL, SCOPE_LABEL } from "../constants/label.const";
import { useRateSet, useSaveRateSet } from "../hooks/use-rate-queries";
import type { RateSetDetail } from "../models/rate.model";
import { rateListsFromRows } from "../utils/rate-file";
import { BLANK_LIST, rateSetSchema, toFormValues, toRequest, type RateFormValues } from "../utils/rate-form";

export default function RateForm() {
  const { id } = useParams({ strict: false }) as { id?: string };
  const { data, isLoading } = useRateSet(id);
  if (id && isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  return <RateFormBody key={data?.id ?? "new"} rateSet={id ? data : undefined} />;
}

function RateFormBody({ rateSet }: { rateSet: RateSetDetail | undefined }) {
  const navigate = useNavigate();
  const save = useSaveRateSet(rateSet?.id);
  const { data: classifications } = useClassifications();
  const { data: barangays } = useBarangays();
  const { data: zones } = useZones();
  const { data: routes } = useRoutes();
  const readOnly = rateSet?.isLocked ?? false;

  const { control, handleSubmit, trigger, setValue } = useForm<RateFormValues>({
    resolver: zodResolver(rateSetSchema),
    defaultValues: rateSet
      ? toFormValues(rateSet)
      : { name: "", method: "WholeUsageBracket", scope: "Location", scopeId: null, effectiveFrom: "", effectiveTo: null, isActive: true, lists: [BLANK_LIST()] },
  });
  const { fields, append, remove, replace } = useFieldArray({ control, name: "lists" });
  const scope = useWatch({ control, name: "scope" });
  const method = useWatch({ control, name: "method" });
  const scopeId = useWatch({ control, name: "scopeId" });
  // A target chosen for one scope means nothing under another: start over when the scope changes.
  const previousScope = useRef(scope);
  useEffect(() => {
    if (previousScope.current === scope) return;
    previousScope.current = scope;
    setValue("scopeId", null);
  }, [scope, setValue]);
  const activeClassifications = useMemo(() => (classifications ?? []).filter((c) => c.isActive), [classifications]);

  const targets = useMemo(() => {
    if (scope === "Barangay") return (barangays ?? []).map((b) => ({ value: b.id, label: b.name }));
    if (scope === "Zone") return (zones ?? []).map((z) => ({ value: z.id, label: `${z.name} · ${z.barangayName}` }));
    if (scope === "Route") return (routes ?? []).map((r) => ({ value: r.id, label: `${r.name} · ${r.zoneName}` }));
    return [];
  }, [scope, barangays, zones, routes]);

  // A tariff never goes live straight from a file: the file fills in this form, to be looked over and saved.
  const [filled, setFilled] = useState<{ errors: string[]; lists: number } | null>(null);
  const fillFrom = async (file: File) => {
    try {
      const { rows, mapping } = await readSpreadsheet(file, IMPORT_KINDS.rates.columns);
      const { lists, errors } = mapping.missing.length > 0
        ? { lists: [], errors: [`The file has no ${mapping.missing.join(", ")} column.`] }
        : rateListsFromRows(rows, activeClassifications);
      if (errors.length === 0 && lists.length === 0) errors.push("The file has no rows.");
      if (errors.length === 0) {
        replace(lists);
        void trigger("lists");
      }
      setFilled({ errors, lists: lists.length });
    } catch {
      setFilled({ errors: ["This file could not be read. Use an Excel (.xlsx) or CSV file."], lists: 0 });
    }
  };

  const submit = handleSubmit(async (values) => {
    const saved = await save.mutateAsync(toRequest(values));
    await navigate({ to: "/rates/$id", params: { id: saved.id } });
  });

  return (
    <>
      <PageHeader title={rateSet ? rateSet.name : "New rate set"} subtitle="Who it applies to, from when, and the price list of each classification."
        actions={!rateSet && (
          <>
            <Button icon={<DownloadOutlined />} onClick={() => void openFile(importApi.templateUrl(IMPORT_KINDS.rates), { download: "water-works-rates-template.xlsx" })}>Download the template</Button>
            <Upload accept=".xlsx,.xls,.csv" maxCount={1} showUploadList={false} disabled={!classifications} beforeUpload={(file) => { void fillFrom(file); return false; }}>
              <Button icon={<UploadOutlined />} disabled={!classifications}>Fill in from a file</Button>
            </Upload>
          </>
        )} />
      {filled && (filled.errors.length > 0 ? (
        <Alert className="mb-4!" type="error" showIcon message="The price lists were not filled in. Fix the file and choose it again."
          description={<ul className="mb-0 pl-4">{filled.errors.map((e) => <li key={e}>{e}</li>)}</ul>} />
      ) : (
        <Alert className="mb-4!" type="success" showIcon message={`${filled.lists} price list${filled.lists === 1 ? "" : "s"} filled in below. Give the rate set a name and a first day, look it over, then save.`} />
      ))}
      {readOnly && (
        <Alert className="mb-4!" type="info" showIcon icon={undefined}
          message="Bills already use this rate set, so it can't change."
          description="To change the tariff, add a new rate set that takes effect on a later date. This one stays as it was, so old bills can still be explained." />
      )}
      <Row gutter={16}>
        <Col xs={24} xl={rateSet ? 16 : 24}>
          <Form layout="vertical" onFinish={() => void submit()} disabled={readOnly}>
            <Card title="Rate set" className="mb-4">
              <Row gutter={16}>
                <Col xs={24} md={12}><TextField control={control} name="name" label="Name" required maxLength={100} placeholder="e.g. 2027 tariff" /></Col>
                <Col xs={24} md={12}>
                  <SelectField control={control} name="method" label="How the charge is worked out" required
                    options={(Object.keys(METHOD_LABEL) as (keyof typeof METHOD_LABEL)[]).map((m) => ({ value: m, label: METHOD_LABEL[m] }))}
                    hint={METHOD_HELP[method]} />
                </Col>
                <Col xs={24} md={8}>
                  <SelectField control={control} name="scope" label="Applies to" required
                    options={(Object.keys(SCOPE_LABEL) as (keyof typeof SCOPE_LABEL)[]).map((s) => ({ value: s, label: SCOPE_LABEL[s] }))} />
                </Col>
                <Col xs={24} md={16}>
                  {scope === "Consumer" ? (
                    <Form.Item label="Consumer" required>
                      <ConsumerSelect addable value={scopeId} initialLabel={rateSet?.scopeName}
                        onChange={(id) => setValue("scopeId", id, { shouldValidate: true, shouldDirty: true })} />
                    </Form.Item>
                  ) : scope !== "Location" ? (
                    <SelectField control={control} name="scopeId" label={SCOPE_LABEL[scope].replace(/^An? /, "").replace(/^./, (c) => c.toUpperCase())} required options={targets} placeholder="Choose" />
                  ) : null}
                </Col>
                <Col xs={24} md={8}><DateField control={control} name="effectiveFrom" label="First day" required /></Col>
                <Col xs={24} md={8}><DateField control={control} name="effectiveTo" label="Last day" hint="Leave empty while it stays in force." /></Col>
                <Col xs={24} md={8}><SwitchField control={control} name="isActive" label="Status" /></Col>
              </Row>
            </Card>

            <Typography.Title level={5}>Price lists</Typography.Title>
            <Typography.Paragraph type="secondary">
              One list per classification, and optionally per meter size (a list for the exact size wins over one for any size).
              The first tier usually holds the minimum charge for the volume it includes; the last tier has no limit.
            </Typography.Paragraph>
            {fields.map((field, index) => (
              <PriceListEditor key={field.id} control={control} trigger={trigger} index={index} classifications={activeClassifications}
                readOnly={readOnly} canRemove={fields.length > 1} onRemove={() => remove(index)} />
            ))}
            {!readOnly && (
              <Button type="dashed" icon={<PlusOutlined />} onClick={() => append(BLANK_LIST())} className="mb-4">Add a price list</Button>
            )}

            {!readOnly && (
              <div className="flex gap-2">
                <Button type="primary" htmlType="submit" loading={save.isPending}>Save</Button>
                <Button onClick={() => navigate({ to: "/rates" })}>Cancel</Button>
              </div>
            )}
          </Form>
        </Col>
        {rateSet && (
          <Col xs={24} xl={8}><RateCalculator rateSet={rateSet} /></Col>
        )}
      </Row>
    </>
  );
}

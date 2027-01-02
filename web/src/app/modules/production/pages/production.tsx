import { useEffect, useMemo, useState } from "react";
import { Alert, App, Button, Card, Select, Tag } from "antd";
import { DeleteOutlined, EditOutlined, FileTextOutlined, PlusOutlined } from "@ant-design/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate } from "@tanstack/react-router";
import { useWatch, type Control } from "react-hook-form";
import { z } from "zod";
import httpClient from "@onepunch/core/http/http-client";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import { REPORTS_VIEW } from "@/app/modules/analytics/constants/areas.const";
import { useReadingPeriods } from "@/app/modules/readings/hooks/use-reading-queries";
import { useZones } from "@/app/modules/structure/hooks/use-structure-queries";
import { ActiveTag } from "@/shared/components/active-tag";
import { EditModal } from "@/shared/components/edit-modal";
import { DateField, NumberField, SelectField, SwitchField, TextAreaField, TextField } from "@/shared/components/form-fields";
import { PageHeader } from "@/shared/components/page-header";
import { RowActions } from "@/shared/components/row-actions";
import { formatDate, formatReading } from "@/shared/utils/format";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "production");
const KEY = ["waterworks", "production"] as const;

type Kind = "Source" | "ZoneMeter";
interface Source { id: string; name: string; kind: Kind; zoneId: string | null; zoneName: string | null; barangayName: string | null; notes: string | null; isActive: boolean }
interface Row {
  sourceId: string; name: string; kind: Kind; zoneName: string | null; suggestedPrevious: number | null; previousReading: number | null; currentReading: number | null;
  volume: number | null; readOn: string | null; notes: string | null; recordedBy: string | null;
}
interface Sheet { periodId: string; periodName: string; isLocked: boolean; rows: Row[] }

const KINDS = [{ value: "Source", label: "Source (well, spring, plant or water bought)" }, { value: "ZoneMeter", label: "Zone meter (water entering one zone)" }];
const kindTag = (kind: Kind) => <Tag color={kind === "Source" ? "blue" : undefined}>{kind === "Source" ? "Source" : "Zone meter"}</Tag>;
const number = (v: number | null) => (v === null ? "" : formatReading(v));

const sourceSchema = z.object({
  name: z.string().trim().min(1, "Name is required").max(100, "At most 100 characters"),
  kind: z.enum(["Source", "ZoneMeter"]),
  zoneId: z.string().nullable(),
  notes: z.string().max(500, "At most 500 characters").nullable(),
  isActive: z.boolean(),
}).refine((v) => v.kind === "Source" || !!v.zoneId, { path: ["zoneId"], message: "Choose the zone this meter measures" });
type SourceForm = z.infer<typeof sourceSchema>;

const amount = z.number().min(0, "0 or more").nullable();
const logSchema = z.object({
  how: z.enum(["readings", "volume"]), previousReading: amount, currentReading: amount, volume: amount, readOn: z.string().nullable(), notes: z.string().max(500, "At most 500 characters").nullable(),
}).superRefine((v, ctx) => {
  const need = (path: "previousReading" | "currentReading" | "volume") => { if (v[path] === null) ctx.addIssue({ code: "custom", path: [path], message: "Enter it" }); };
  if (v.how === "volume") return need("volume");
  need("previousReading"); need("currentReading");
  if (v.previousReading !== null && v.currentReading !== null && v.currentReading < v.previousReading)
    ctx.addIssue({ code: "custom", path: ["currentReading"], message: "Below the previous reading. If the meter was replaced, enter the volume instead." });
});
type LogForm = z.infer<typeof logSchema>;

function LogFields({ control }: { control: Control<LogForm> }) {
  const how = useWatch({ control, name: "how" });
  return (
    <>
      <SelectField control={control} name="how" label="Enter" options={[{ value: "readings", label: "The meter's readings" }, { value: "volume", label: "The volume (meter replaced, or an estimate)" }]} />
      {how === "readings" && <NumberField control={control} name="previousReading" label="Previous reading" required min={0} precision={3} stepper={false} />}
      <NumberField control={control} name="currentReading" label="Present reading" required={how === "readings"} min={0} precision={3} stepper={false}
        hint={how === "volume" ? "Optional: next month starts from it." : undefined} />
      {how === "volume" && <NumberField control={control} name="volume" label="Volume (m³)" required min={0} precision={3} stepper={false} />}
      <DateField control={control} name="readOn" label="Read on" />
      <TextAreaField control={control} name="notes" label="Note" rows={2} maxLength={500} />
    </>
  );
}

function SourcesCard() {
  const client = useQueryClient();
  const { data, isLoading } = useQuery({ queryKey: [...KEY, "sources"], queryFn: () => httpClient.getUnwrapped<Source[]>(`${ENDPOINT}/sources`) });
  const [editing, setEditing] = useState<Source | "new" | null>(null);
  const { data: zones } = useZones(undefined);
  const save = useMutation({
    mutationFn: ({ id, body }: { id: string | null; body: SourceForm }) => (id ? httpClient.putUnwrapped(`${ENDPOINT}/sources/${id}`, body) : httpClient.postUnwrapped(`${ENDPOINT}/sources`, body)),
    onSuccess: () => client.invalidateQueries({ queryKey: KEY }),
  });
  const initial = useMemo<SourceForm>(() => editing && editing !== "new"
    ? { name: editing.name, kind: editing.kind, zoneId: editing.zoneId, notes: editing.notes, isActive: editing.isActive }
    : { name: "", kind: "Source", zoneId: null, notes: null, isActive: true }, [editing]);
  return (
    <Card className="mt-4" title="Sources and zone meters"
      extra={<PermissionGate permission="waterworks:Master Data:Create"><Button icon={<PlusOutlined />} onClick={() => setEditing("new")}>Add</Button></PermissionGate>}>
      <FitTable<Source>
        rowKey="id" size="middle" loading={isLoading} dataSource={data ?? []} pagination={false} locale={{ emptyText: "Add each well, spring or other place where water enters your network." }}
        columns={[
          { title: "Name", dataIndex: "name" },
          { title: "Kind", dataIndex: "kind", render: kindTag },
          { title: "Zone", key: "zone", render: (_, s) => (s.zoneName ? `${s.zoneName}, ${s.barangayName}` : "Whole network") },
          { title: "Note", dataIndex: "notes" },
          { title: "Status", dataIndex: "isActive", width: 110, render: (v: boolean) => <ActiveTag active={v} /> },
          { title: "", key: "edit", width: 56, render: (_, s) => <PermissionGate permission="waterworks:Master Data:Edit"><IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(s)} /></PermissionGate> },
        ]}
      />
      <EditModal<SourceForm> open={editing !== null} title={editing === "new" ? "Add a source or zone meter" : "Edit"} schema={sourceSchema} initial={initial} saving={save.isPending} onClose={() => setEditing(null)}
        onSave={async (body) => { await save.mutateAsync({ id: editing && editing !== "new" ? editing.id : null, body: { ...body, zoneId: body.zoneId || null } }); setEditing(null); }}>
        {(control) => (
          <>
            <TextField control={control} name="name" label="Name" required maxLength={100} placeholder="e.g. Pump station 1" />
            <SelectField control={control} name="kind" label="Kind" required options={KINDS}
              hint="Only sources add to the water produced. A zone meter measures water a source already counted, to show the loss of that zone." />
            <SelectField control={control} name="zoneId" label="Zone" allowClear placeholder="Whole network" options={(zones ?? []).map((z) => ({ value: z.id, label: `${z.name}, ${z.barangayName}` }))}
              hint="For a source, choose a zone only if all its water goes there." />
            <TextAreaField control={control} name="notes" label="Note" rows={2} maxLength={500} />
            <SwitchField control={control} name="isActive" label="Status" />
          </>
        )}
      </EditModal>
    </Card>
  );
}

/** What each source and zone meter measured in a billing month. The water balance report compares it with the bills. */
export default function ProductionPage() {
  const client = useQueryClient();
  const navigate = useNavigate();
  const { modal } = App.useApp();
  const canRecord = useHasPermission("waterworks:Reading:Capture");
  const { data: periods } = useReadingPeriods();
  const [periodId, setPeriodId] = useState<string | undefined>();
  useEffect(() => {
    if (!periodId && periods?.length) setPeriodId((periods.find((p) => !p.isLocked) ?? periods[0]).id);
  }, [periods, periodId]);
  const url = `${ENDPOINT}/periods/${periodId}`;
  const { data: sheet, isLoading } = useQuery({ queryKey: [...KEY, "sheet", periodId], enabled: !!periodId, queryFn: () => httpClient.getUnwrapped<Sheet>(url) });
  const done = { onSuccess: () => { void client.invalidateQueries({ queryKey: KEY }); void client.invalidateQueries({ queryKey: ["waterworks", "reports"] }); } };
  const record = useMutation({ mutationFn: ({ id, body }: { id: string; body: unknown }) => httpClient.putUnwrapped(`${url}/sources/${id}`, body), ...done });
  const clear = useMutation({ mutationFn: (id: string) => httpClient.delete(`${url}/sources/${id}`), ...done });
  const [editing, setEditing] = useState<Row | null>(null);
  const initial = useMemo<LogForm>(() => ({
    how: editing && editing.volume !== null && editing.previousReading === null ? "volume" : "readings",
    previousReading: editing?.previousReading ?? editing?.suggestedPrevious ?? null, currentReading: editing?.currentReading ?? null, volume: editing?.volume ?? null,
    readOn: editing?.readOn ?? null, notes: editing?.notes ?? null,
  }), [editing]);
  const canEdit = canRecord && !sheet?.isLocked;
  const rows = sheet?.rows ?? [];
  const produced = rows.filter((r) => r.kind === "Source").reduce((sum, r) => sum + (r.volume ?? 0), 0);

  return (
    <>
      <PageHeader title="Water produced" subtitle="What went into the network each billing month, for the water balance report."
        actions={
          <PermissionGate permission={REPORTS_VIEW}>
            <Button icon={<FileTextOutlined />} disabled={!periodId} onClick={() => void navigate({ to: "/reports/$key", params: { key: "water-balance" }, search: { periodId } as never })}>Water balance report</Button>
          </PermissionGate>
        } />
      <Card>
        <label className="mb-4 flex w-52 flex-col gap-1">Billing period
          <Select placeholder="Choose the month" value={periodId} onChange={setPeriodId} options={(periods ?? []).map((p) => ({ value: p.id, label: p.name }))} />
        </label>
        {sheet?.isLocked && <Alert className="mb-4" type="info" showIcon message={`${sheet.periodName} is locked, so it can't be changed.`} />}
        <FitTable<Row>
          rowKey="sourceId" size="middle" loading={isLoading} dataSource={rows} pagination={false} locale={{ emptyText: "Add your sources below, then enter what each one produced." }}
          footer={() => <strong>Produced by the sources: {formatReading(produced)} m³</strong>}
          columns={[
            { title: "Name", dataIndex: "name" },
            { title: "Kind", dataIndex: "kind", render: kindTag },
            { title: "Zone", dataIndex: "zoneName", render: (v: string | null) => v ?? "Whole network" },
            { title: "Previous reading", dataIndex: "previousReading", align: "right", render: number },
            { title: "Present reading", dataIndex: "currentReading", align: "right", render: number },
            { title: "Volume (m³)", dataIndex: "volume", align: "right", render: (v: number | null) => (v === null ? <Tag color="orange">Not recorded</Tag> : <strong>{formatReading(v)}</strong>) },
            { title: "Read on", dataIndex: "readOn", render: (v: string | null) => (v ? formatDate(v) : "") },
            { title: "Note", dataIndex: "notes" },
            {
              title: "", key: "actions", width: 90,
              render: (_, r) => canEdit && (
                <RowActions>
                  <IconAction title={r.volume === null ? "Enter" : "Edit"} icon={<EditOutlined />} write onClick={() => setEditing(r)} />
                  {r.volume !== null && (
                    <IconAction title="Clear" icon={<DeleteOutlined />} write
                      onClick={() => modal.confirm({ title: `Clear what ${r.name} measured in ${sheet?.periodName}?`, okText: "Clear", okButtonProps: { danger: true }, onOk: () => clear.mutateAsync(r.sourceId) })} />
                  )}
                </RowActions>
              ),
            },
          ]}
        />
      </Card>
      <SourcesCard />
      <EditModal<LogForm> open={editing !== null} title={`${editing?.name ?? ""} · ${sheet?.periodName ?? ""}`} schema={logSchema} initial={initial} saving={record.isPending} onClose={() => setEditing(null)}
        onSave={async (v) => {
          const typed = v.how === "volume";
          await record.mutateAsync({ id: editing!.sourceId, body: { previousReading: typed ? null : v.previousReading, currentReading: v.currentReading, volume: typed ? v.volume : null, readOn: v.readOn, notes: v.notes || null } });
          setEditing(null);
        }}>
        {(control) => <LogFields control={control} />}
      </EditModal>
    </>
  );
}

import { useMemo, useState } from "react";
import { Alert, App, Button, Card, Form, Select, Tag, Typography } from "antd";
import { DeleteOutlined, EditOutlined, PlusOutlined, SendOutlined } from "@ant-design/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useController, useWatch, type Control } from "react-hook-form";
import { z } from "zod";
import httpClient from "@onepunch/core/http/http-client";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import { ActiveTag } from "@/shared/components/active-tag";
import { EditModal } from "@/shared/components/edit-modal";
import { SelectField, SwitchField } from "@/shared/components/form-fields";
import { PageHeader } from "@/shared/components/page-header";
import { RowActions } from "@/shared/components/row-actions";
import { NOT_SCHEDULED, REPORT_SECTIONS } from "./report-pages.const";
import { DAYS, hourLabel, whenLabel, type Frequency } from "./schedule-words";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "report-schedules");
const KEY = ["waterworks", "report-schedules"] as const;

type Format = "Pdf" | "Excel" | "Csv";
interface Schedule {
  id: string; reportKey: string; reportTitle: string; format: Format; frequency: Frequency; dayOfWeek: string | null; dayOfMonth: number | null; hour: number;
  recipientIds: string[]; recipientNames: string[]; isActive: boolean; createdBy: string; nextAt: string | null; lastSentAt: string | null; lastError: string | null;
}
interface Recipient { userId: string; name: string; email: string }

const schema = z.object({
  reportKey: z.string().min(1, "Choose the report"),
  format: z.enum(["Pdf", "Excel", "Csv"]),
  frequency: z.enum(["Daily", "Weekly", "Monthly"]),
  dayOfWeek: z.string().min(1, "Choose the day"),
  dayOfMonth: z.string().min(1, "Choose the day"),
  hour: z.string().min(1, "Choose the hour"),
  recipientIds: z.array(z.string()).min(1, "Choose who receives it").max(20, "At most 20 people"),
  isActive: z.boolean(),
});
type FormValues = z.infer<typeof schema>;
const BLANK: FormValues = { reportKey: "", format: "Pdf", frequency: "Monthly", dayOfWeek: "Monday", dayOfMonth: "1", hour: "7", recipientIds: [], isActive: true };

const REPORTS = REPORT_SECTIONS.map((s) => ({ label: s.label, options: s.reports.filter((r) => !NOT_SCHEDULED.includes(r.key)).map((r) => ({ value: r.key, label: r.label })) })).filter((s) => s.options.length > 0);
const FORMATS = [{ value: "Pdf", label: "PDF" }, { value: "Excel", label: "Excel" }, { value: "Csv", label: "CSV" }];
const FREQUENCIES = [
  { value: "Daily", label: "Every day, about the day before" },
  { value: "Weekly", label: "Every week, about the 7 days before" },
  { value: "Monthly", label: "Every month, about the month before" },
];
const HOURS = Array.from({ length: 24 }, (_, h) => ({ value: String(h), label: hourLabel(h) }));
const MONTH_DAYS = Array.from({ length: 28 }, (_, i) => ({ value: String(i + 1), label: String(i + 1) }));
const stamp = (v: string) => new Date(v).toLocaleString(undefined, { dateStyle: "medium", timeStyle: "short" });

function DayField({ control }: { control: Control<FormValues> }) {
  const frequency = useWatch({ control, name: "frequency" });
  if (frequency === "Weekly") return <SelectField control={control} name="dayOfWeek" label="Day of the week" required options={DAYS.map((d) => ({ value: d, label: d }))} />;
  if (frequency === "Monthly") return <SelectField control={control} name="dayOfMonth" label="Day of the month" required options={MONTH_DAYS} />;
  return null;
}

function RecipientsField({ control, recipients, loading }: { control: Control<FormValues>; recipients: Recipient[]; loading: boolean }) {
  const { field, fieldState } = useController({ control, name: "recipientIds" });
  // Someone on the list who may no longer receive reports would show as a bare id, and block saving.
  const known = new Set(recipients.map((r) => r.userId));
  return (
    <Form.Item label="Send to" required validateStatus={fieldState.error ? "error" : undefined} help={fieldState.error?.message}
      extra="Members who may export reports. Anyone who leaves or loses that permission stops receiving it.">
      <Select mode="multiple" showSearch optionFilterProp="label" placeholder="Choose people" loading={loading}
        value={loading ? [] : field.value.filter((id) => known.has(id))} onChange={field.onChange} onBlur={field.onBlur}
        options={recipients.map((r) => ({ value: r.userId, label: `${r.name} (${r.email})` }))} />
    </Form.Item>
  );
}

/** Reports that email themselves, every day, week or month. */
export default function ScheduledReportsPage() {
  const client = useQueryClient();
  const { message, modal } = App.useApp();
  const { data, isLoading } = useQuery({ queryKey: KEY, queryFn: () => httpClient.getUnwrapped<Schedule[]>(ENDPOINT) });
  const [editing, setEditing] = useState<Schedule | "new" | null>(null);
  const recipients = useQuery({ queryKey: [...KEY, "recipients"], queryFn: () => httpClient.getUnwrapped<Recipient[]>(`${ENDPOINT}/recipients`), enabled: editing !== null });
  const refresh = () => client.invalidateQueries({ queryKey: KEY });
  const save = useMutation({
    mutationFn: ({ id, body }: { id: string | null; body: unknown }) => (id ? httpClient.putUnwrapped(`${ENDPOINT}/${id}`, body) : httpClient.postUnwrapped(ENDPOINT, body)),
    onSuccess: refresh,
  });
  const remove = useMutation({ mutationFn: (id: string) => httpClient.delete(`${ENDPOINT}/${id}`), onSuccess: refresh });
  const send = useMutation({ mutationFn: (id: string) => httpClient.postUnwrapped<number>(`${ENDPOINT}/${id}/send`, {}) });

  const initial = useMemo<FormValues>(() => editing && editing !== "new"
    ? { ...editing, dayOfWeek: editing.dayOfWeek ?? "Monday", dayOfMonth: String(editing.dayOfMonth ?? 1), hour: String(editing.hour) }
    : BLANK, [editing]);

  const confirmSend = (s: Schedule) => modal.confirm({
    title: `Send ${s.reportTitle} now?`,
    content: `It goes to everyone on its list: ${s.recipientNames.join(", ") || "nobody at the moment"}.`,
    okText: "Send",
    onOk: async () => { const n = await send.mutateAsync(s.id); void message.success(`Handed over for sending to ${n} ${n === 1 ? "person" : "people"}.`); },
  });
  const confirmRemove = (s: Schedule) => modal.confirm({
    title: `Stop sending ${s.reportTitle}?`, content: "The schedule is deleted. The report itself stays.", okText: "Delete", okButtonProps: { danger: true }, onOk: () => remove.mutateAsync(s.id),
  });

  return (
    <>
      <PageHeader title="Scheduled reports" subtitle="Reports emailed by themselves to members of this location."
        actions={<Button type="primary" icon={<PlusOutlined />} onClick={() => setEditing("new")}>Schedule a report</Button>} />
      <Card>
        <Alert className="mb-4" type="info" showIcon message="These files can carry consumers' names and what they owe. Send them only to people who need them." />
        <FitTable<Schedule>
          rowKey="id" size="middle" loading={isLoading} dataSource={data ?? []} pagination={false}
          locale={{ emptyText: "Nothing is scheduled yet." }}
          columns={[
            { title: "Report", dataIndex: "reportTitle", render: (v: string, s) => <>{v} <Tag>{FORMATS.find((f) => f.value === s.format)?.label}</Tag></> },
            { title: "Sent", key: "when", render: (_, s) => whenLabel(s) },
            { title: "To", key: "to", render: (_, s) => s.recipientNames.join(", ") || <Typography.Text type="secondary">{s.recipientIds.length} on the list</Typography.Text> },
            { title: "Next", dataIndex: "nextAt", render: (v: string | null) => (v ? stamp(v) : "") },
            {
              title: "Last sent", key: "last",
              render: (_, s) => <>{s.lastSentAt ? stamp(s.lastSentAt) : "Not yet"}{s.lastError && <Typography.Text type="danger" className="block">{s.lastError}</Typography.Text>}</>,
            },
            { title: "Status", dataIndex: "isActive", width: 110, render: (v: boolean) => <ActiveTag active={v} /> },
            {
              title: "", key: "actions", width: 130,
              render: (_, s) => (
                <RowActions>
                  <IconAction title="Send now" icon={<SendOutlined />} write onClick={() => confirmSend(s)} />
                  <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing(s)} />
                  <IconAction title="Delete" icon={<DeleteOutlined />} write onClick={() => confirmRemove(s)} />
                </RowActions>
              ),
            },
          ]}
        />
      </Card>
      <EditModal<FormValues>
        open={editing !== null} title={editing === "new" ? "Schedule a report" : "Edit scheduled report"} schema={schema} initial={initial} saving={save.isPending}
        okDisabled={!recipients.data} onClose={() => setEditing(null)}
        onSave={async (v) => {
          const known = new Set((recipients.data ?? []).map((r) => r.userId));
          await save.mutateAsync({
            id: editing && editing !== "new" ? editing.id : null,
            body: {
              reportKey: v.reportKey, format: v.format, frequency: v.frequency, hour: Number(v.hour), isActive: v.isActive, recipientIds: v.recipientIds.filter((id) => known.has(id)),
              dayOfWeek: v.frequency === "Weekly" ? v.dayOfWeek : null, dayOfMonth: v.frequency === "Monthly" ? Number(v.dayOfMonth) : null,
            },
          });
          setEditing(null);
        }}
      >
        {(control) => (
          <>
            <SelectField control={control} name="reportKey" label="Report" required options={REPORTS} placeholder="Choose the report"
              hint="A report of a billing month uses the month of the last day it is about." />
            <SelectField control={control} name="format" label="File" required options={FORMATS} />
            <SelectField control={control} name="frequency" label="How often" required options={FREQUENCIES} />
            <DayField control={control} />
            <SelectField control={control} name="hour" label="Time" required options={HOURS} hint="Philippine time. It goes out within a few minutes after." />
            <RecipientsField control={control} recipients={recipients.data ?? []} loading={recipients.isLoading} />
            <SwitchField control={control} name="isActive" label="Status" />
          </>
        )}
      </EditModal>
    </>
  );
}

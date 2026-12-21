import { useState } from "react";
import { Card, Checkbox, Input, InputNumber, Modal, Select, Tag, Typography } from "antd";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { PlusOutlined } from "@ant-design/icons";
import httpClient from "@onepunch/core/http/http-client";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useClassifications } from "@/app/modules/master-data/hooks/use-master-data-queries";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "surcharges");
const KEY = ["waterworks", "surcharges"] as const;

interface Surcharge { id: string; name: string; amount: number; classificationId: string | null; classificationName: string | null; isActive: boolean }
interface Draft { id?: string; name: string; amount: number; classificationId: string | null; isActive: boolean }

export default function SurchargesPage() {
  const currency = useCurrency();
  const client = useQueryClient();
  const { data, isLoading } = useQuery({ queryKey: KEY, queryFn: () => httpClient.getUnwrapped<Surcharge[]>(ENDPOINT) });
  const { data: classifications } = useClassifications();
  const [draft, setDraft] = useState<Draft | null>(null);
  const save = useMutation({
    mutationFn: (d: Draft) => d.id
      ? httpClient.putUnwrapped(`${ENDPOINT}/${d.id}`, { name: d.name, amount: d.amount, classificationId: d.classificationId, isActive: d.isActive })
      : httpClient.postUnwrapped(ENDPOINT, { name: d.name, amount: d.amount, classificationId: d.classificationId, isActive: d.isActive }),
    onSuccess: () => client.invalidateQueries({ queryKey: KEY }),
  });

  return (
    <>
      <PageHeader
        title="Surcharges"
        subtitle="Fixed charges added to every bill, such as garbage, sewer or maintenance. A location with none bills the water charge alone."
        actions={<PermissionGate permission="waterworks:Rates:Create"><Button type="primary" icon={<PlusOutlined />} onClick={() => setDraft({ name: "", amount: 0, classificationId: null, isActive: true })}>New surcharge</Button></PermissionGate>}
      />
      <Card>
        <FitTable<Surcharge> rowKey="id" size="small" loading={isLoading} dataSource={data ?? []} pagination={false} locale={{ emptyText: "No surcharges. Bills carry the water charge alone." }}
          columns={[
            { title: "Name", dataIndex: "name" },
            { title: "Amount", dataIndex: "amount", align: "right", render: (v: number) => formatMoney(v, currency) },
            { title: "Applies to", dataIndex: "classificationName", render: (v: string | null) => v ?? "Every consumer" },
            { title: "Status", dataIndex: "isActive", render: (v: boolean) => <Tag color={v ? "green" : "default"}>{v ? "Active" : "Off"}</Tag> },
            { title: "", key: "edit", render: (_, r) => <PermissionGate permission="waterworks:Rates:Edit"><Button type="link" onClick={() => setDraft({ id: r.id, name: r.name, amount: r.amount, classificationId: r.classificationId, isActive: r.isActive })}>Edit</Button></PermissionGate> },
          ]} />
        <Typography.Paragraph type="secondary" className="mt-3 mb-0">A change applies to the bills made after it. Make the month's bills again to include it in drafts.</Typography.Paragraph>
      </Card>
      <Modal open={draft !== null} title={draft?.id ? "Edit surcharge" : "New surcharge"} onCancel={() => setDraft(null)} okText="Save" confirmLoading={save.isPending}
        okButtonProps={{ disabled: !draft?.name.trim() || !(draft?.amount > 0) }}
        onOk={async () => { await save.mutateAsync(draft!); setDraft(null); }}>
        {draft && (
          <div className="flex flex-col gap-3">
            <Input placeholder="Name, for example Garbage fee" maxLength={100} value={draft.name} onChange={(e) => setDraft({ ...draft, name: e.target.value })} />
            <InputNumber className="w-full" min={0} precision={2} value={draft.amount} onChange={(v) => setDraft({ ...draft, amount: v ?? 0 })} />
            <Select allowClear placeholder="Every consumer" value={draft.classificationId ?? undefined} onChange={(v) => setDraft({ ...draft, classificationId: v ?? null })}
              options={(classifications ?? []).map((c) => ({ value: c.id, label: c.name }))} />
            <Checkbox checked={draft.isActive} onChange={(e) => setDraft({ ...draft, isActive: e.target.checked })}>Active</Checkbox>
          </div>
        )}
      </Modal>
    </>
  );
}

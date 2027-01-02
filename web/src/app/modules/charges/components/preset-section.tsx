import { useMemo, useState } from "react";
import { Card, Dropdown, Tag, Typography, message } from "antd";
import { DeleteOutlined, EditOutlined, PlusOutlined } from "@ant-design/icons";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { ConfirmAction } from "@onepunch/ui/components/confirm-action/confirm-action";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { RowActions } from "@/shared/components/row-actions";
import { useCurrency } from "@/shared/hooks/use-currency";
import { useDeletePreset, usePresets } from "../hooks/use-charge-queries";
import { BLANK_DISCOUNT, BLANK_PENALTY, BLANK_SURCHARGE, type ChargeKind, type DiscountTypeRequest, type PenaltyRequest, type SurchargeRequest } from "../models/charge.model";
import { describeDiscount, describePenalty, describeSurcharge } from "../utils/charge-summary";
import { DiscountModal } from "./discount-section";
import { PenaltyModal } from "./penalty-section";
import type { PresetDraft } from "./preset-fields";
import { errorText } from "./step-modal";
import { SurchargeModal } from "./surcharge-section";

const EDIT = "waterworks:Location Settings:Edit";
const KIND_COLOR: Record<ChargeKind, string> = { Penalty: "red", Discount: "green", Surcharge: "blue" };

interface Row { id: string; kind: ChargeKind; title: string; description: string; summary: string; sortOrder: number; values: PenaltyRequest | DiscountTypeRequest | SurchargeRequest }
type Editing = { kind: ChargeKind; draft: PresetDraft; values: PenaltyRequest | DiscountTypeRequest | SurchargeRequest } | null;

/** The location's own starting points for adding charges. Nothing here is billed: a preset only fills the form. */
export function PresetSection() {
  const currency = useCurrency();
  const { data, isLoading } = usePresets();
  const remove = useDeletePreset();
  const [editing, setEditing] = useState<Editing>(null);

  const rows = useMemo<Row[]>(() => [
    ...(data?.penalties ?? []).map((p): Row => ({ id: p.id, kind: "Penalty", title: p.title, description: p.description, sortOrder: p.sortOrder, values: p.values, summary: describePenalty(p.values, currency) })),
    ...(data?.discounts ?? []).map((p): Row => ({ id: p.id, kind: "Discount", title: p.title, description: p.description, sortOrder: p.sortOrder, values: p.values, summary: describeDiscount(p.values, currency) })),
    ...(data?.surcharges ?? []).map((p): Row => ({ id: p.id, kind: "Surcharge", title: p.title, description: p.description, sortOrder: p.sortOrder, values: p.values, summary: describeSurcharge(p.values, currency) })),
  ], [data, currency]);

  const add = (kind: ChargeKind) => setEditing({
    kind, draft: { title: "", description: "", sortOrder: 0 },
    values: kind === "Penalty" ? BLANK_PENALTY : kind === "Discount" ? BLANK_DISCOUNT : BLANK_SURCHARGE,
  });
  const removePreset = async (row: Row) => {
    try { await remove.mutateAsync(row.id); void message.success(`Removed "${row.title}".`); }
    catch (e) { void message.error(errorText(e) ?? "It couldn't be removed."); }
  };

  return (
    <Card>
      <div className="mb-3 flex items-start justify-between gap-4">
        <Typography.Paragraph type="secondary" className="!mb-0 max-w-2xl">
          Your starting points for adding charges. Picking one in "New …" only fills the form, so you can change it before saving. New locations start with a few examples; change, remove or add your own. You can also keep any existing charge as a preset from its "More" menu.
        </Typography.Paragraph>
        <PermissionGate permission={EDIT}>
          <Dropdown trigger={["click"]} menu={{ items: [{ key: "Surcharge", label: "Surcharge preset" }, { key: "Penalty", label: "Penalty preset" }, { key: "Discount", label: "Discount preset" }], onClick: ({ key }) => add(key as ChargeKind) }}>
            <Button type="primary" icon={<PlusOutlined />}>New preset</Button>
          </Dropdown>
        </PermissionGate>
      </div>
      <FitTable<Row> rowKey="id" size="small" loading={isLoading} dataSource={rows} pagination={false} locale={{ emptyText: "No presets. Charges are added from a blank form." }}
        columns={[
          { title: "Kind", dataIndex: "kind", render: (k: ChargeKind) => <Tag color={KIND_COLOR[k]}>{k}</Tag> },
          { title: "Title", dataIndex: "title" },
          { title: "About", dataIndex: "description" },
          { title: "What it fills in", dataIndex: "summary", ellipsis: true },
          {
            title: "", key: "a", render: (_, r) => (
              <RowActions>
                <PermissionGate permission={EDIT}>
                  <IconAction title="Edit" icon={<EditOutlined />} write onClick={() => setEditing({ kind: r.kind, draft: { id: r.id, title: r.title, description: r.description, sortOrder: r.sortOrder }, values: r.values })} />
                  <ConfirmAction verb="Remove" subject="preset" name={r.title} consequence="Charges already made from it are not affected." onConfirm={() => void removePreset(r)}>
                    <span><IconAction title="Remove" icon={<DeleteOutlined />} danger write /></span>
                  </ConfirmAction>
                </PermissionGate>
              </RowActions>
            ),
          },
        ]} />
      {editing?.kind === "Penalty" && <PenaltyModal key={editing.draft.id ?? "new"} editing={{ body: editing.values as PenaltyRequest }} preset={editing.draft} onClose={() => setEditing(null)} />}
      {editing?.kind === "Surcharge" && <SurchargeModal key={editing.draft.id ?? "new"} editing={{ body: editing.values as SurchargeRequest }} preset={editing.draft} onClose={() => setEditing(null)} />}
      {editing?.kind === "Discount" && <DiscountModal key={editing.draft.id ?? "new"} editing={{ body: editing.values as DiscountTypeRequest }} preset={editing.draft} onClose={() => setEditing(null)} />}
    </Card>
  );
}

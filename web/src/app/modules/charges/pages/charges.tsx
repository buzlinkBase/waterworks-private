import { useState, type ReactNode } from "react";
import { SettingOutlined } from "@ant-design/icons";
import { useNavigate, useParams } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { SectionLayout } from "@/shared/components/section-layout";
import { FeeSchedule } from "@/app/modules/applications/components/fee-schedule";
import { DiscountSection } from "../components/discount-section";
import { EarlyPaymentSection } from "../components/early-payment-section";
import { PenaltySection } from "../components/penalty-section";
import { PresetSection } from "../components/preset-section";
import { SurchargeSection } from "../components/surcharge-section";
import { TerminologyModal } from "../components/terminology-modal";
import { VatSection } from "../components/vat-section";
import { useTerminology } from "../hooks/use-charge-queries";

const PANES: Record<string, ReactNode> = {
  vat: <VatSection />,
  surcharges: <SurchargeSection />,
  discounts: <DiscountSection />,
  penalties: <PenaltySection />,
  "early-payment": <EarlyPaymentSection />,
  "connection-fees": <FeeSchedule />,
  presets: <PresetSection />,
};

/** E-VAT, surcharges, penalties, early payment incentives, discount types and connection fees: every price besides the water, in one place. */
export default function Charges() {
  const words = useTerminology();
  const navigate = useNavigate();
  const { tab } = useParams({ strict: false }) as { tab?: string };
  const [renaming, setRenaming] = useState(false);
  const canSurcharges = useHasPermission("waterworks:Rates:View");
  const canPenalties = useHasPermission("waterworks:Location Settings:View");
  const canDiscounts = useHasPermission("waterworks:Discount:View");
  const canFees = useHasPermission("waterworks:Service Application:View");

  const groups = [
    { title: "On the bill", items: [
      { key: "vat", label: "E-VAT", can: canSurcharges },
      { key: "surcharges", label: `${words.surcharge}s`, can: canSurcharges },
      { key: "discounts", label: `${words.discount} types`, can: canDiscounts },
    ] },
    { title: "Paying late or early", items: [
      { key: "penalties", label: `${words.penalty} types`, can: canPenalties },
      { key: "early-payment", label: "Early payment", can: canPenalties },
    ] },
    { title: "New connections", items: [{ key: "connection-fees", label: "Connection fees", can: canFees }] },
    { title: "Starting points", items: [{ key: "presets", label: "Presets", can: canPenalties }] },
  ].map((g) => ({ title: g.title, items: g.items.filter((i) => i.can).map(({ key, label }) => ({ key, label })) })).filter((g) => g.items.length > 0);
  const sections = groups.flatMap((g) => g.items);
  const active = sections.find((s) => s.key === tab)?.key ?? sections[0]?.key;

  return (
    <>
      <PageHeader title="Charges" subtitle="What a bill charges besides the water: E-VAT, add-on charges, late-payment penalties, early payment incentives and discounts. Also what a new connection pays. Name them your way, set when they apply, and try a bill before saving."
        actions={<PermissionGate permission="waterworks:Location Settings:Edit"><Button icon={<SettingOutlined />} onClick={() => setRenaming(true)}>Your words</Button></PermissionGate>} />
      {active && <SectionLayout groups={groups} panes={PANES} active={active} onChange={(key) => void navigate({ to: "/charges/$tab", params: { tab: key } })} />}
      <TerminologyModal open={renaming} onClose={() => setRenaming(false)} />
    </>
  );
}

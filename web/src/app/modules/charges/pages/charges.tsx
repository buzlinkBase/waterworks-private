import { useState } from "react";
import { Tabs } from "antd";
import { SettingOutlined } from "@ant-design/icons";
import { useNavigate, useParams } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { FeeSchedule } from "@/app/modules/applications/components/fee-schedule";
import { DiscountSection } from "../components/discount-section";
import { PenaltySection } from "../components/penalty-section";
import { PresetSection } from "../components/preset-section";
import { SurchargeSection } from "../components/surcharge-section";
import { TerminologyModal } from "../components/terminology-modal";
import { VatSection } from "../components/vat-section";
import { useTerminology } from "../hooks/use-charge-queries";

const TABS = ["vat", "surcharges", "penalties", "discounts", "connection-fees", "presets"] as const;
type Tab = (typeof TABS)[number];

/** E-VAT, surcharges, penalties, discount types and connection fees: every price besides the water, in one place. */
export default function Charges() {
  const words = useTerminology();
  const navigate = useNavigate();
  const { tab } = useParams({ strict: false }) as { tab?: string };
  const [renaming, setRenaming] = useState(false);
  const canSurcharges = useHasPermission("waterworks:Rates:View");
  const canPenalties = useHasPermission("waterworks:Location Settings:View");
  const canDiscounts = useHasPermission("waterworks:Discount:View");
  const canFees = useHasPermission("waterworks:Service Application:View");

  const items = [
    canSurcharges && { key: "vat", label: "E-VAT", children: <VatSection /> },
    canSurcharges && { key: "surcharges", label: `${words.surcharge}s`, children: <SurchargeSection /> },
    canPenalties && { key: "penalties", label: `${words.penalty} types`, children: <PenaltySection /> },
    canDiscounts && { key: "discounts", label: `${words.discount} types`, children: <DiscountSection /> },
    canFees && { key: "connection-fees", label: "Connection fees", children: <FeeSchedule /> },
    canPenalties && { key: "presets", label: "Presets", children: <PresetSection /> },
  ].filter(Boolean) as { key: Tab; label: string; children: React.ReactNode }[];
  const active = items.find((i) => i.key === tab)?.key ?? items[0]?.key;

  return (
    <>
      <PageHeader title="Charges" subtitle="What a bill charges besides the water: E-VAT, add-on charges, late-payment penalties and discounts. Also what a new connection pays. Name them your way, set when they apply, and try a bill before saving."
        actions={<PermissionGate permission="waterworks:Location Settings:Edit"><Button icon={<SettingOutlined />} onClick={() => setRenaming(true)}>Your words</Button></PermissionGate>} />
      <Tabs activeKey={active} items={items} onChange={(key) => void navigate({ to: "/charges/$tab", params: { tab: key } })} />
      <TerminologyModal open={renaming} onClose={() => setRenaming(false)} />
    </>
  );
}

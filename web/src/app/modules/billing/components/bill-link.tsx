import { useState } from "react";
import { Button } from "antd";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { BillDrawer } from "./bill-drawer";

interface Props { billId: string; children: React.ReactNode }

/** A bill number that opens the bill's details in place. Plain text for someone who can't view bills. */
export function BillLink({ billId, children }: Props) {
  const canView = useHasPermission("waterworks:Bill:View");
  const [open, setOpen] = useState(false);
  if (!canView) return <>{children}</>;
  return (
    <>
      <Button type="link" size="small" className="h-auto p-0" onClick={() => setOpen(true)}>{children}</Button>
      <BillDrawer billId={open ? billId : null} onClose={() => setOpen(false)} />
    </>
  );
}

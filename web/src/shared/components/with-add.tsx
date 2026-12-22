import { useState, type ReactNode } from "react";
import { Button, Tooltip } from "antd";
import { PlusOutlined } from "@ant-design/icons";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";

/** A select with its "+" beside it: `add` is an <AddXxx /> button that sets up a new entry without leaving the dialog or page. */
export function WithAdd({ add, children }: { add: ReactNode; children: ReactNode }) {
  return (
    <div className="flex items-start gap-2">
      <div className="min-w-0 flex-1 [&_.ant-select]:w-full">{children}</div>
      {add}
    </div>
  );
}

interface AddProps {
  /** Who may create the entry; the button is hidden for everyone else. */
  permission: string;
  /** What it adds, for the tooltip: "Add a classification". */
  label: string;
  disabled?: boolean;
  /** The dialog to show while open. */
  dialog: (state: { open: boolean; close: () => void }) => ReactNode;
}

/** The "+" button and the dialog it opens. Each configuration kind wraps this once. */
export function AddButton({ permission, label, disabled, dialog }: AddProps) {
  const [open, setOpen] = useState(false);
  return (
    <PermissionGate permission={permission}>
      <Tooltip title={label}>
        <Button icon={<PlusOutlined />} aria-label={label} disabled={disabled} onClick={() => setOpen(true)} />
      </Tooltip>
      {/* The dialog is portalled, but React still bubbles its submit to a surrounding form: stop it so saving here never saves that page. */}
      <span className="contents" onSubmit={(e) => e.stopPropagation()}>{dialog({ open, close: () => setOpen(false) })}</span>
    </PermissionGate>
  );
}

import { cloneElement, createContext, useContext, useEffect, useState, type ReactElement, type ReactNode } from "react";
import { Button, Divider, type SelectProps } from "antd";
import { PlusOutlined } from "@ant-design/icons";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";

interface AddAction {
  label: string;
  open: () => void;
}

/** Lets an <AddXxx /> hand its action to the select it belongs to. */
const AddActionContext = createContext<(action: AddAction | null) => void>(() => {});

/** A select with "Add ..." above its options: `add` is an <AddXxx /> that sets up a new entry without leaving the dialog or page. */
export function WithAdd({ add, children }: { add: ReactNode; children: ReactElement<SelectProps> }) {
  const [action, setAction] = useState<AddAction | null>(null);
  const [open, setOpen] = useState(false);
  const select = cloneElement(children, {
    open,
    onOpenChange: setOpen,
    popupRender: (menu) =>
      action && !children.props.disabled ? (
        <>
          <Button type="text" block className="justify-start!" icon={<PlusOutlined />}
            // Keeps the search box focused, so the dropdown stays open until the click.
            onMouseDown={(e) => e.preventDefault()}
            onClick={() => { setOpen(false); action.open(); }}>
            {action.label}
          </Button>
          <Divider className="my-1!" />
          {menu}
        </>
      ) : (
        menu
      ),
  });

  return (
    <div className="[&_.ant-select]:w-full">
      {select}
      <AddActionContext.Provider value={setAction}>{add}</AddActionContext.Provider>
    </div>
  );
}

interface AddProps {
  /** Who may create the entry; the action is hidden for everyone else. */
  permission: string;
  /** What it adds: "Add a classification". */
  label: string;
  disabled?: boolean;
  /** The dialog to show while open. */
  dialog: (state: { open: boolean; close: () => void }) => ReactNode;
}

/** Offers the action to the select while it is mounted, which is only for those permitted. */
export function OfferAdd({ label, open }: AddAction) {
  const offer = useContext(AddActionContext);
  useEffect(() => {
    offer({ label, open });
    return () => offer(null);
  }, [offer, label, open]);
  return null;
}

/** The "Add ..." action of a select and the dialog it opens. Each configuration kind wraps this once. */
export function AddButton({ permission, label, disabled, dialog }: AddProps) {
  const [open, setOpen] = useState(false);
  const [show] = useState(() => () => setOpen(true));
  return (
    <PermissionGate permission={permission}>
      {!disabled && <OfferAdd label={label} open={show} />}
      {/* The dialog is portalled, but React still bubbles its submit to a surrounding form: stop it so saving here never saves that page. */}
      <span className="contents" onSubmit={(e) => e.stopPropagation()}>{dialog({ open, close: () => setOpen(false) })}</span>
    </PermissionGate>
  );
}

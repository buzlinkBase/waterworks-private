import { Dropdown } from "antd";
import { DownOutlined, UploadOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IMPORT_KINDS, type ImportKindId } from "../constants/import-kinds";

interface Props {
  /** One opens that import; several offer a choice of those the person may load. */
  kinds: ImportKindId[];
  label?: string;
  size?: "small" | "middle";
}

/** Import from a file, for whoever may add the same records by hand. */
export function ImportButton({ kinds: asked, label = "Import", size }: Props) {
  const navigate = useNavigate();
  const kinds = asked.filter((id) => authStorage.hasAnyPermission(IMPORT_KINDS[id].permission));
  if (kinds.length === 0) return null;
  const open = (id: ImportKindId) => navigate({ to: (IMPORT_KINDS[id].formPath ?? `/import/${id}`) as never });
  return (
    <PermissionGate permission={IMPORT_KINDS[kinds[0]].permission}>
      {kinds.length === 1 ? (
        <Button size={size} icon={<UploadOutlined />} onClick={() => void open(kinds[0])}>{label}</Button>
      ) : (
        <Dropdown trigger={["click"]} menu={{ items: kinds.map((id) => ({ key: id, label: IMPORT_KINDS[id].title })), onClick: ({ key }) => void open(key as ImportKindId) }}>
          <Button size={size} icon={<UploadOutlined />}>{label} <DownOutlined /></Button>
        </Dropdown>
      )}
    </PermissionGate>
  );
}

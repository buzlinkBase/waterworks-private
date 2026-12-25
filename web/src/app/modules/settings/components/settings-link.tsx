import { SettingOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import type { SettingsSection } from "../models/settings.model";

/** From a page to the section of Settings that holds its rules. */
export function SettingsLink({ section }: { section: SettingsSection }) {
  const navigate = useNavigate();
  return (
    <PermissionGate permission="waterworks:Location Settings:View">
      <Button icon={<SettingOutlined />} onClick={() => void navigate({ to: "/settings/$section", params: { section } })}>Settings</Button>
    </PermissionGate>
  );
}

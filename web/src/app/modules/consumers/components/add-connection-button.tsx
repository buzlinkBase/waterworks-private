import { Dropdown, Typography } from "antd";
import { DownOutlined, FileAddOutlined, FormOutlined, PlusOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { Button } from "@onepunch/ui/components/button/button";

function Choice({ title, detail }: { title: string; detail: string }) {
  return (
    <div className="max-w-72 py-1">
      <div className="font-medium">{title}</div>
      <Typography.Text type="secondary" className="text-xs!">{detail}</Typography.Text>
    </div>
  );
}

/** Another connection of the same owner: applied for, or registered straight away when it is already in service. */
export function AddConnectionButton({ consumerId }: { consumerId: string }) {
  const navigate = useNavigate();
  const canOpenApplications = useHasPermission("waterworks:Service Application:View");
  const canApply = useHasPermission("waterworks:Service Application:Create") && canOpenApplications;
  const canRegister = useHasPermission("waterworks:Consumer:Create");
  if (!canApply && !canRegister) return null;

  const items = [
    ...(canApply
      ? [{
          key: "apply", icon: <FileAddOutlined />,
          label: <Choice title="Apply for a new connection" detail="Still to be installed. Goes through inspection, approval and fees." />,
          onClick: () => void navigate({ to: "/applications", search: { existingConsumer: consumerId } } as never),
        }]
      : []),
    ...(canRegister
      ? [{
          key: "register", icon: <FormOutlined />,
          label: <Choice title="Register an existing connection" detail="Already in service. Active once saved, with no approval or fees." />,
          onClick: () => void navigate({ to: "/consumers/new", search: { connectionOf: consumerId } } as never),
        }]
      : []),
  ];
  return (
    <Dropdown trigger={["click"]} placement="bottomRight" menu={{ items }}>
      <Button icon={<PlusOutlined />}>Add another connection <DownOutlined className="text-xs" /></Button>
    </Dropdown>
  );
}

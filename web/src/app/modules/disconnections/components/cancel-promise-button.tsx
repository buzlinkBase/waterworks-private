import { Popconfirm } from "antd";
import { CloseCircleOutlined } from "@ant-design/icons";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { useCancelPromise } from "../hooks/use-disconnection-queries";

export function CancelPromiseButton({ id }: { id: string }) {
  const cancel = useCancelPromise();
  return (
    <PermissionGate permission="waterworks:Disconnection:Request">
      <Popconfirm title="Cancel this promise?" description="They can be listed for disconnection again right away." okText="Cancel the promise" cancelText="Keep it" onConfirm={() => cancel.mutateAsync(id)}>
        <Button size="small" icon={<CloseCircleOutlined />} loading={cancel.isPending}>Cancel promise</Button>
      </Popconfirm>
    </PermissionGate>
  );
}

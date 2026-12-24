import { Result } from "antd";
import { Button } from "@onepunch/ui/components/button/button";
import { useNavigate } from "@tanstack/react-router";

export function NotFoundPage() {
  const navigate = useNavigate();
  return (
    <Result
      status="404"
      title="Page not found"
      subTitle="The page you are looking for does not exist."
      extra={
        <Button type="primary" onClick={() => navigate({ to: "/home" })}>
          Back to Water Works
        </Button>
      }
    />
  );
}

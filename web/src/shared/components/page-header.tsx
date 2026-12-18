import type { ReactNode } from "react";
import { Typography } from "antd";

interface Props {
  title: string;
  subtitle?: ReactNode;
  actions?: ReactNode;
}

/** The title row every page starts with: the heading, a line saying what the page is for, and its actions. */
export function PageHeader({ title, subtitle, actions }: Props) {
  return (
    <div className="mb-4 flex flex-wrap items-start justify-between gap-3">
      <div>
        <Typography.Title level={3} className="m-0">
          {title}
        </Typography.Title>
        {subtitle && <Typography.Text type="secondary">{subtitle}</Typography.Text>}
      </div>
      {actions && <div className="flex flex-wrap gap-2">{actions}</div>}
    </div>
  );
}

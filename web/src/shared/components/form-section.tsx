import type { ReactNode } from "react";
import { Card, Typography } from "antd";

interface Props {
  title: string;
  description?: ReactNode;
  children: ReactNode;
}

/** One group of a long form: what it is about on the left, its fields on the right (stacked on a small screen). */
export function FormSection({ title, description, children }: Props) {
  return (
    <Card>
      <section aria-label={title} className="grid gap-x-10 gap-y-4 lg:grid-cols-[15rem_minmax(0,1fr)]">
        <div>
          <Typography.Title level={5} className="m-0!">{title}</Typography.Title>
          {description && <Typography.Text type="secondary">{description}</Typography.Text>}
        </div>
        {/* The last row's own bottom margin would double the card's padding. */}
        <div className="-mb-4 grid items-start gap-x-4 sm:grid-cols-6">{children}</div>
      </section>
    </Card>
  );
}

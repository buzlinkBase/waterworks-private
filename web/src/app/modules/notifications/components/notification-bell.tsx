import { useState } from "react";
import { Badge, Empty, Popover, Tooltip } from "antd";
import { BellOutlined, CheckSquareOutlined, PauseCircleOutlined, ToolOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { formatDateTime } from "@/shared/utils/format";
import { useMarkNotificationsRead, useNotifications } from "../hooks/use-notification-queries";
import type { AppNotification } from "../models/notification.model";

const ICONS = { Approval: <CheckSquareOutlined />, Job: <ToolOutlined />, Interruption: <PauseCircleOutlined /> };

/** What the signed-in person should know: requests to approve, jobs given to them, water interruptions. */
export function NotificationBell() {
  const [open, setOpen] = useState(false);
  const navigate = useNavigate();
  const { data, isError } = useNotifications();
  const markRead = useMarkNotificationsRead();
  const items = data?.items ?? [];
  const unread = data?.unread ?? 0;

  const openItem = (n: AppNotification) => {
    setOpen(false);
    if (!n.isRead) markRead.mutate([n.id]);
    void navigate({ to: n.path });
  };

  const content = (
    <div className="w-80 max-w-[80vw]">
      <div className="mb-2 flex min-h-8 items-center justify-between">
        <strong>Notifications</strong>
        {unread > 0 && <Button type="link" size="small" loading={markRead.isPending} onClick={() => markRead.mutate(null)}>Mark all as read</Button>}
      </div>
      {items.length === 0 ? (
        <Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description={isError ? "The notifications could not be loaded." : "No notifications yet"} />
      ) : (
        <ul className="m-0 max-h-96 list-none overflow-y-auto p-0">
          {items.map((n) => (
            <li key={n.id}>
              <button type="button" className="flex w-full cursor-pointer gap-3 rounded-lg border-0 bg-transparent px-2 py-2 text-left text-inherit hover:bg-(--bg-hover)" onClick={() => openItem(n)}>
                <span className="mt-0.5 text-(--primary)">{ICONS[n.kind]}</span>
                <span className="min-w-0 flex-1">
                  <span className={n.isRead ? "block" : "block font-semibold"}>{n.title}{n.count > 1 && ` (${n.count})`}</span>
                  {n.body && <span className="block text-xs text-gray-500">{n.body}</span>}
                  <span className="block text-xs text-gray-500">{formatDateTime(n.sentAt)}</span>
                </span>
                {!n.isRead && <Badge status="processing" aria-label="New" />}
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );

  return (
    <Popover trigger="click" placement="bottomRight" open={open} onOpenChange={setOpen} content={content}>
      <Tooltip title={open ? undefined : "Notifications"}>
        <button type="button" className="header-collapse-trigger" aria-label={unread > 0 ? `Notifications, ${unread} new` : "Notifications"}>
          <Badge count={unread} size="small" overflowCount={99}><BellOutlined /></Badge>
        </button>
      </Tooltip>
    </Popover>
  );
}

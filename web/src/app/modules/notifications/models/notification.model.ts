export interface AppNotification {
  id: string; kind: "Approval" | "Job" | "Interruption"; title: string; body: string | null; path: string;
  /** How many of the same came at once. */
  count: number; sentAt: string; isRead: boolean;
}
export interface NotificationList { unread: number; items: AppNotification[] }

import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { NotificationList } from "../models/notification.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "notifications");

/** Asked every minute in the background, so a failure shows in the list and not as a pop-up each time. */
export const notificationApi = {
  list: () => httpClient.getUnwrapped<NotificationList>(ENDPOINT, { _skipErrorNotification: true }),
  /** Null: all of them. */
  markRead: (ids: string[] | null) => httpClient.postUnwrapped<NotificationList>(`${ENDPOINT}/read`, { ids }, { _skipErrorNotification: true }),
};

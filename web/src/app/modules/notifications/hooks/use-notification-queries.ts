import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { notificationApi } from "../services/notification.api";

const KEY = ["waterworks", "notifications"] as const;

/** Asked again every minute, and when the person comes back to the tab. */
export const useNotifications = () => useQuery({ queryKey: KEY, queryFn: notificationApi.list, refetchInterval: 60_000, refetchOnWindowFocus: true });

export const useMarkNotificationsRead = () => {
  const queryClient = useQueryClient();
  return useMutation({ mutationFn: notificationApi.markRead, onSuccess: (list) => queryClient.setQueryData(KEY, list) });
};

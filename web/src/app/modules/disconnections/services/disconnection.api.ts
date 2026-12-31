import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { ConsumerOrderBody, Candidate, DisconnectBody, FinalCharge, Notice, Order, OrderPage, OrderQuery, Rules, VisitResult } from "../models/disconnection.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "disconnections");

export const disconnectionApi = {
  rules: () => httpClient.getUnwrapped<Rules>(`${ENDPOINT}/rules`),
  saveRules: (body: Rules) => httpClient.putUnwrapped<Rules>(`${ENDPOINT}/rules`, body),
  candidates: () => httpClient.getUnwrapped<Candidate[]>(`${ENDPOINT}/candidates`),
  create: (consumerIds: string[], notes: string | null) => httpClient.postUnwrapped<Order[]>(`${ENDPOINT}/orders`, { consumerIds, notes }),
  createFor: (consumerId: string, body: ConsumerOrderBody) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/consumers/${consumerId}/orders`, body),
  requestReconnectionFor: (consumerId: string) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/consumers/${consumerId}/request-reconnection`),
  notices: () => httpClient.getUnwrapped<Notice[]>(`${ENDPOINT}/notices`),
  /** Files, for openFile. */
  noticesPdf: `${ENDPOINT}/notices/print`,
  crewSheetPdf: `${ENDPOINT}/crew-sheet`,
  blankApplicationPdf: `${ENDPOINT}/application-form`,
  applicationPdf: (id: string) => `${ENDPOINT}/orders/${id}/application-form`,
  candidatesXlsx: `${ENDPOINT}/candidates/export`,
  // The form shows the reason itself, so the shared error toast is skipped.
  finalCharge: (id: string, on: string | null, reading: number | null) =>
    httpClient.getUnwrapped<FinalCharge>(`${ENDPOINT}/orders/${id}/final-charge`, { params: { on: on ?? undefined, reading: reading ?? undefined }, _skipErrorNotification: true }),
  visit: (id: string, body: { on: string | null; result: VisitResult; note: string | null }) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/orders/${id}/visits`, body),
  undoReconnection: (id: string) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/orders/${id}/undo-reconnection`),
  orders: (params: OrderQuery) => httpClient.getUnwrapped<OrderPage>(`${ENDPOINT}/orders`, { params }),
  approve: (id: string, note: string | null) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/orders/${id}/approve`, { note }),
  reject: (id: string, reason: string) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/orders/${id}/reject`, { reason }),
  cancel: (id: string) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/orders/${id}/cancel`),
  disconnect: (id: string, body: DisconnectBody) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/orders/${id}/disconnect`, body),
  requestReconnection: (id: string) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/orders/${id}/request-reconnection`),
  reconnect: (id: string, on: string | null) => httpClient.postUnwrapped<Order>(`${ENDPOINT}/orders/${id}/reconnect`, { on }),
};

import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { PagedResult } from "@/shared/models/paged-result.model";
import type { Channel, CollectionReport, ConsumerHit, Due, PaymentPage, PaymentQuery, Payment, ReceiveRequest, Session } from "../models/cashiering.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "cashiering");

export const cashieringApi = {
  receiptUrl: (paymentId: string) => `${ENDPOINT}/payments/${paymentId}/receipt`,
  channels: () => httpClient.getUnwrapped<Channel[]>(`${ENDPOINT}/channels`),
  session: () => httpClient.getUnwrapped<Session | null>(`${ENDPOINT}/session`),
  open: (openingFloat: number) => httpClient.postUnwrapped<Session>(`${ENDPOINT}/session/open`, { openingFloat }),
  close: (countedCash: number, notes: string | null) => httpClient.postUnwrapped<Session>(`${ENDPOINT}/session/close`, { countedCash, notes }),
  sessions: (from?: string, to?: string) => httpClient.getUnwrapped<Session[]>(`${ENDPOINT}/sessions`, { params: { from, to } }),
  lookup: (search: string) => httpClient.getUnwrapped<ConsumerHit[]>(`${ENDPOINT}/lookup`, { params: { search } }),
  consumers: (search: string, page: number) => httpClient.getUnwrapped<PagedResult<ConsumerHit>>(`${ENDPOINT}/consumers`, { params: { search, page } }),
  due: (consumerId: string) => httpClient.getUnwrapped<Due>(`${ENDPOINT}/consumers/${consumerId}/due`),
  receive: (body: ReceiveRequest) => httpClient.postUnwrapped<Payment>(`${ENDPOINT}/payments`, body),
  payments: (params: PaymentQuery) => httpClient.getUnwrapped<PaymentPage>(`${ENDPOINT}/payments`, { params }),
  reverse: (id: string, reason: string) => httpClient.postUnwrapped<Payment>(`${ENDPOINT}/payments/${id}/reverse`, { reason }),
  undoReversal: (id: string, reason: string) => httpClient.postUnwrapped<Payment>(`${ENDPOINT}/payments/${id}/undo-reversal`, { reason }),
  collections: (from: string, to: string) => httpClient.getUnwrapped<CollectionReport>(`${ENDPOINT}/collections`, { params: { from, to } }),
};

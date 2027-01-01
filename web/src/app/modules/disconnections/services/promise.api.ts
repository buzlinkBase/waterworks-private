import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { PaymentPromise, PromiseBody } from "../models/disconnection.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "payment-promises");

export const promiseApi = {
  list: (consumerId?: string) => httpClient.getUnwrapped<PaymentPromise[]>(ENDPOINT, { params: { consumerId } }),
  limit: () => httpClient.getUnwrapped<{ daysAhead: number }>(`${ENDPOINT}/limit`),
  record: (consumerId: string, body: PromiseBody) => httpClient.postUnwrapped<PaymentPromise>(`${ENDPOINT}/consumers/${consumerId}`, body),
  cancel: (id: string) => httpClient.postUnwrapped<PaymentPromise>(`${ENDPOINT}/${id}/cancel`),
};

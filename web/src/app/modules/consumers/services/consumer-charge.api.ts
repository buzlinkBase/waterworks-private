import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { ConsumerCharge, ConsumerChargeRequest } from "../models/consumer-charge.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "consumer-charges");

export const consumerChargeApi = {
  list: (consumerId: string) => httpClient.getUnwrapped<ConsumerCharge[]>(ENDPOINT, { params: { consumerId } }),
  save: (id: string | null, body: ConsumerChargeRequest) =>
    id ? httpClient.putUnwrapped<ConsumerCharge>(`${ENDPOINT}/${id}`, body) : httpClient.postUnwrapped<ConsumerCharge>(ENDPOINT, body),
  setActive: (id: string, isActive: boolean) => httpClient.postUnwrapped<ConsumerCharge>(`${ENDPOINT}/${id}/active`, { isActive }),
};

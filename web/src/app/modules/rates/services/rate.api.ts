import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { CalculationRequest, RateSetDetail, RateSetListItem, RateSetRequest, TariffResult } from "../models/rate.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "rates");

export const rateApi = {
  list: () => httpClient.getUnwrapped<RateSetListItem[]>(ENDPOINT),
  get: (id: string) => httpClient.getUnwrapped<RateSetDetail>(`${ENDPOINT}/${id}`),
  save: (id: string | null, body: RateSetRequest) =>
    id ? httpClient.putUnwrapped<RateSetDetail>(`${ENDPOINT}/${id}`, body) : httpClient.postUnwrapped<RateSetDetail>(ENDPOINT, body),
  calculate: (id: string, body: CalculationRequest) => httpClient.postUnwrapped<TariffResult>(`${ENDPOINT}/${id}/calculate`, body),
};

import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type {
  AssignMeterRequest, CloseAccountRequest, ClosureDto, ClosurePreview, ConsumerActivity, ConsumerDetail, ConsumerPage, ConsumerQuery, ConsumerRequest, LedgerPage, LedgerQuery, OpeningBalanceRequest,
} from "../models/consumer.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "consumers");

export const consumerApi = {
  search: (params: ConsumerQuery) => httpClient.getUnwrapped<ConsumerPage>(ENDPOINT, { params }),
  get: (id: string) => httpClient.getUnwrapped<ConsumerDetail>(`${ENDPOINT}/${id}`),
  ledger: (id: string, params: LedgerQuery) => httpClient.getUnwrapped<LedgerPage>(`${ENDPOINT}/${id}/ledger`, { params }),
  create: (body: ConsumerRequest) => httpClient.postUnwrapped<ConsumerDetail>(ENDPOINT, body),
  update: (id: string, body: ConsumerRequest) => httpClient.putUnwrapped<ConsumerDetail>(`${ENDPOINT}/${id}`, body),
  openingBalance: (id: string, body: OpeningBalanceRequest) => httpClient.postUnwrapped<ConsumerDetail>(`${ENDPOINT}/${id}/opening-balance`, body),
  closurePreview: (id: string, on: string | null, reading: number | null) =>
    httpClient.getUnwrapped<ClosurePreview>(`${ENDPOINT}/${id}/closure-preview`, { params: { on: on ?? undefined, reading: reading ?? undefined } }),
  close: (id: string, body: CloseAccountRequest) => httpClient.postUnwrapped<ClosureDto>(`${ENDPOINT}/${id}/close`, body),
  closure: (id: string) => httpClient.getUnwrapped<ClosureDto | null>(`${ENDPOINT}/${id}/closure`),
  activity: (id: string) => httpClient.getUnwrapped<ConsumerActivity>(`${ENDPOINT}/${id}/activity`),
  linkConnection: (id: string, consumerId: string) => httpClient.postUnwrapped<ConsumerDetail>(`${ENDPOINT}/${id}/connections`, { consumerId }),
  unlinkConnection: (id: string) => httpClient.delete<ConsumerDetail>(`${ENDPOINT}/${id}/connections`),
  assignMeter: (id: string, body: AssignMeterRequest) => httpClient.postUnwrapped<ConsumerDetail>(`${ENDPOINT}/${id}/meter`, body),
};

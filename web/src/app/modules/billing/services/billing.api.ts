import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type {
  BillDetail, BillException, BillPage, BillQuery, BillSettings, BoardZoneRow, GenerateRequest, PostResult, ReleaseResult, RunSummary,
} from "../models/billing.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "billing");

export const billingApi = {
  url: (path: string) => `${ENDPOINT}/${path}`,
  board: (periodId: string) => httpClient.getUnwrapped<BoardZoneRow[]>(`${ENDPOINT}/board`, { params: { periodId } }),
  runs: (periodId?: string) => httpClient.getUnwrapped<RunSummary[]>(`${ENDPOINT}/runs`, { params: { periodId } }),
  run: (id: string) => httpClient.getUnwrapped<RunSummary>(`${ENDPOINT}/runs/${id}`),
  generate: (body: GenerateRequest) => httpClient.postUnwrapped<RunSummary>(`${ENDPOINT}/runs`, body, { timeout: 300_000 }),
  bills: (runId: string, params: BillQuery) => httpClient.getUnwrapped<BillPage>(`${ENDPOINT}/runs/${runId}/bills`, { params }),
  exceptions: (runId: string) => httpClient.getUnwrapped<BillException[]>(`${ENDPOINT}/runs/${runId}/exceptions`),
  bill: (id: string) => httpClient.getUnwrapped<BillDetail>(`${ENDPOINT}/bills/${id}`),
  post: (runId: string) => httpClient.postUnwrapped<PostResult>(`${ENDPOINT}/runs/${runId}/post`, undefined, { timeout: 300_000 }),
  release: (runId: string) => httpClient.postUnwrapped<ReleaseResult>(`${ENDPOINT}/runs/${runId}/release`),
  settings: () => httpClient.getUnwrapped<BillSettings>(`${ENDPOINT}/bill-settings`),
  saveSettings: (body: BillSettings) => httpClient.putUnwrapped<BillSettings>(`${ENDPOINT}/bill-settings`, body),
};

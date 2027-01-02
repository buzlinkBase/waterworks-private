import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type {
  BillDetail, BillException, BillPage, BillQuery, BillSettings, BoardZoneRow, CatchUpRules, GenerateRequest, PostResult, ReleaseResult, RemoveRunResult, RunSummary,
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
  remove: (runId: string, reason: string | null) => httpClient.postUnwrapped<RemoveRunResult>(`${ENDPOINT}/runs/${runId}/remove`, { reason }, { timeout: 300_000 }),
  removeBill: (billId: string, reason: string | null) => httpClient.postUnwrapped<RunSummary>(`${ENDPOINT}/bills/${billId}/remove`, { reason }),
  catchUpRules: () => httpClient.getUnwrapped<CatchUpRules>(`${ENDPOINT}/catch-up-rules`),
  saveCatchUpRules: (body: CatchUpRules) => httpClient.putUnwrapped<CatchUpRules>(`${ENDPOINT}/catch-up-rules`, body),
  settings: () => httpClient.getUnwrapped<BillSettings>(`${ENDPOINT}/bill-settings`),
  /** A sample statement as a picture, with these lines on it. Nothing is saved. */
  previewSettings: (body: BillSettings, signal?: AbortSignal) =>
    httpClient.post<Blob>(`${ENDPOINT}/bill-settings/preview`, body, { responseType: "blob", signal, _skipErrorNotification: true } as never),
  saveSettings: (body: BillSettings) => httpClient.putUnwrapped<BillSettings>(`${ENDPOINT}/bill-settings`, body),
};

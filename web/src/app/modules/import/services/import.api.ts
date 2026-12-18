import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { ConsumerImportRequest, ImportPreview, ImportResult } from "../models/import.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "import");

export const importApi = {
  preview: (body: ConsumerImportRequest) =>
    httpClient.postUnwrapped<ImportPreview>(`${ENDPOINT}/consumers/preview`, body, { timeout: 120_000 }),
  commit: (body: ConsumerImportRequest) =>
    httpClient.postUnwrapped<ImportResult>(`${ENDPOINT}/consumers/commit`, body, { timeout: 300_000 }),
};

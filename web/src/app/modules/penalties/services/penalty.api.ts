import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { PenaltyRule } from "../models/penalty.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "penalties");

export const penaltyApi = {
  rule: () => httpClient.getUnwrapped<PenaltyRule>(`${ENDPOINT}/rule`),
  save: (body: PenaltyRule) => httpClient.putUnwrapped<PenaltyRule>(`${ENDPOINT}/rule`, body),
};

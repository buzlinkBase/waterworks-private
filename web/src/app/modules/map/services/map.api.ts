import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { ConsumerMap, LatLng } from "../models/map.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "consumer-map");

export const mapApi = {
  get: () => httpClient.getUnwrapped<ConsumerMap>(ENDPOINT),
  place: (consumerId: string, [latitude, longitude]: LatLng) => httpClient.put(`${ENDPOINT}/${consumerId}`, { latitude, longitude }),
};

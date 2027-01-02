import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type {
  BarangayDto, BarangayRequest, RouteDto, RouteRequest, RouteWalk, ZoneDto, ZoneRequest,
} from "../models/structure.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "structure");

export const structureApi = {
  barangays: () => httpClient.getUnwrapped<BarangayDto[]>(`${ENDPOINT}/barangays`),
  saveBarangay: (id: string | null, body: BarangayRequest) =>
    id ? httpClient.putUnwrapped<BarangayDto>(`${ENDPOINT}/barangays/${id}`, body) : httpClient.postUnwrapped<BarangayDto>(`${ENDPOINT}/barangays`, body),

  zones: (barangayId?: string) => httpClient.getUnwrapped<ZoneDto[]>(`${ENDPOINT}/zones`, { params: { barangayId } }),
  saveZone: (id: string | null, body: ZoneRequest) =>
    id ? httpClient.putUnwrapped<ZoneDto>(`${ENDPOINT}/zones/${id}`, body) : httpClient.postUnwrapped<ZoneDto>(`${ENDPOINT}/zones`, body),

  routes: (zoneId?: string) => httpClient.getUnwrapped<RouteDto[]>(`${ENDPOINT}/routes`, { params: { zoneId } }),
  saveRoute: (id: string | null, body: RouteRequest) =>
    id ? httpClient.putUnwrapped<RouteDto>(`${ENDPOINT}/routes/${id}`, body) : httpClient.postUnwrapped<RouteDto>(`${ENDPOINT}/routes`, body),

  walk: (routeId: string) => httpClient.getUnwrapped<RouteWalk>(`${ENDPOINT}/routes/${routeId}/walk`),
  arrange: (routeId: string, consumerIds: string[]) => httpClient.putUnwrapped<RouteWalk>(`${ENDPOINT}/routes/${routeId}/walk`, { consumerIds }),
};

import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { LocationStatus } from "../models/location-status.model";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "location");

export const locationApi = {
  /** Whether this location has been set up for Water Works. */
  getStatus(): Promise<LocationStatus> {
    return httpClient.getUnwrapped<LocationStatus>(`${ENDPOINT}/status`);
  },

  /** "Set up this location". Safe to repeat: it is also the retry after a failure. */
  setup(): Promise<LocationStatus> {
    return httpClient.postUnwrapped<LocationStatus>(`${ENDPOINT}/setup`);
  },

  /** Deletes all the location has and sets it up again. Answers only when the API runs as Development. */
  purgeAndReseed(): Promise<{ deleted: number; status: LocationStatus }> {
    return httpClient.postUnwrapped(`${buildApiUrl(API_PREFIX.waterworks ?? "", "development")}/purge-and-reseed`);
  },
};

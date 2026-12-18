import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";

const ENDPOINT = buildApiUrl(API_PREFIX.waterworks ?? "", "exports");

/** Spreadsheet downloads. Hand the result to openFile with a file name. */
export const exportApi = {
  consumers: (query: Record<string, string | undefined>) => {
    const search = new URLSearchParams();
    Object.entries(query).forEach(([key, value]) => { if (value) search.set(key, value); });
    const text = search.toString();
    return `${ENDPOINT}/consumers${text ? `?${text}` : ""}`;
  },
  ledger: (consumerId: string) => `${ENDPOINT}/ledger/${consumerId}`,
  aging: (asOf?: string) => `${ENDPOINT}/aging${asOf ? `?asOf=${asOf}` : ""}`,
  payments: (from: string, to: string) => `${ENDPOINT}/payments?from=${from}&to=${to}`,
};

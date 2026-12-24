import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type { ImportKind } from "../constants/import-kinds";
import type { ImportPreview, ImportRequest, ImportResult } from "../models/import.model";

const urlOf = (kind: ImportKind, action: string) =>
  buildApiUrl(API_PREFIX.waterworks ?? "", `import/${kind.consumers || kind.payments ? "" : "masters/"}${kind.id}/${action}`);

/** A consumer row's cells are its own properties; any other row carries them by header. */
export const toBody = (kind: ImportKind, { rows, ...request }: ImportRequest) =>
  ({ ...request, rows: kind.consumers ? rows.map(({ row, cells }) => ({ row, ...cells })) : rows });

export const importApi = {
  /** The Excel file to fill in, with the setup as dropdowns. Hand it to openFile with a file name. */
  templateUrl: (kind: ImportKind) => urlOf(kind, "template"),
  preview: (kind: ImportKind, request: ImportRequest) =>
    httpClient.postUnwrapped<ImportPreview>(urlOf(kind, "preview"), toBody(kind, request), { timeout: 120_000 }),
  commit: (kind: ImportKind, request: ImportRequest) =>
    httpClient.postUnwrapped<ImportResult>(urlOf(kind, "commit"), toBody(kind, request), { timeout: 300_000 }),
};

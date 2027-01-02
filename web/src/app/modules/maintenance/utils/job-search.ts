import type { JobKind, JobOrderQuery, Priority } from "../models/maintenance.model";

export type JobView = "list" | "board" | "map";
export interface JobSearch {
  view: JobView; search?: string;
  /** "Open" when the address says nothing, "All" for every one. */
  status: string;
  priority?: Priority; kind?: JobKind; problemTypeId?: string; crewId?: string; zoneId?: string; assetId?: string; consumerId?: string; scheduledOn?: string; late?: boolean; unassigned?: boolean;
}
const TEXTS = ["search", "priority", "kind", "problemTypeId", "crewId", "zoneId", "assetId", "consumerId", "scheduledOn"] as const;
const FLAGS = ["late", "unassigned"] as const;

/** What the address asks the Job orders page for. The router reads a search for 123 as a number, so all become text. */
export function readJobSearch(raw: Record<string, unknown>): JobSearch {
  const found: Record<string, unknown> = { view: raw.view === "board" || raw.view === "map" ? raw.view : "list", status: raw.status ? String(raw.status) : "Open" };
  for (const key of TEXTS) if (raw[key] !== undefined && raw[key] !== null && raw[key] !== "") found[key] = String(raw[key]);
  for (const key of FLAGS) if (raw[key] === true || raw[key] === "true") found[key] = true;
  return found as unknown as JobSearch;
}

/** The address for it, without what is as usual. */
export const writeJobSearch = (s: JobSearch): Record<string, unknown> =>
  Object.fromEntries(Object.entries(s).filter(([k, v]) => v !== undefined && v !== "" && v !== false && !(k === "view" && v === "list") && !(k === "status" && v === "Open")));

/** The question for the API. The board and the map show the unfinished ones only, all at once. */
export function toJobQuery({ view, status, ...rest }: JobSearch, page: number): JobOrderQuery {
  return view === "list" ? { ...rest, status: status === "All" ? undefined : status, page, pageSize: 25 } : { ...rest, status: "Open", page: 1, pageSize: 200 };
}

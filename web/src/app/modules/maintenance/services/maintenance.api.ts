import httpClient from "@onepunch/core/http/http-client";
import { API_PREFIX, buildApiUrl } from "@/core/http/api-url.util";
import type {
  Asset, AssetQuery, AssetRequest, AssignRequest, ChargeRequest, Crew, CrewCandidates, CrewRequest, FinishRequest, HoldRequest, Interruption, InterruptionPage, InterruptionQuery, InterruptionReach, InterruptionRequest,
  JobLineRequest, JobOrderDetail, JobOrderPage, JobOrderQuery, JobOrderRequest, MaintenanceCounts, MaintenanceRules, Material, MaterialGroup, MaterialRequest, Plan, PlanRequest, ProblemReport, ProblemType, ProblemTypeRequest,
  ServiceRequest, ServiceRequestPage, ServiceRequestQuery, SimilarProblem, SimilarQuery, StepRequest,
} from "../models/maintenance.model";

const BASE = API_PREFIX.waterworks ?? "";
const REQUESTS = buildApiUrl(BASE, "service-requests");
const JOBS = buildApiUrl(BASE, "job-orders");
const MAINTENANCE = buildApiUrl(BASE, "maintenance");

/** Adds a row, or changes the one with the id. */
const save = <TRow>(path: string, id: string | null, body: unknown) => (id ? httpClient.putUnwrapped<TRow>(`${path}/${id}`, body) : httpClient.postUnwrapped<TRow>(path, body));
const step = (id: string, name: string, body: unknown) => httpClient.postUnwrapped<JobOrderDetail>(`${JOBS}/${id}/${name}`, body);

export const requestApi = {
  search: (params: ServiceRequestQuery) => httpClient.getUnwrapped<ServiceRequestPage>(REQUESTS, { params }),
  get: (id: string) => httpClient.getUnwrapped<ServiceRequest>(`${REQUESTS}/${id}`),
  similar: (params: SimilarQuery) => httpClient.getUnwrapped<SimilarProblem[]>(`${REQUESTS}/similar`, { params }),
  save: (id: string | null, body: ProblemReport) => save<ServiceRequest>(REQUESTS, id, body),
  acknowledge: (id: string) => httpClient.postUnwrapped<ServiceRequest>(`${REQUESTS}/${id}/acknowledge`),
  attach: (id: string, jobOrderId: string) => httpClient.postUnwrapped<ServiceRequest>(`${REQUESTS}/${id}/attach`, { jobOrderId }),
  duplicate: (id: string, ofId: string) => httpClient.postUnwrapped<ServiceRequest>(`${REQUESTS}/${id}/duplicate`, { ofId }),
  noAction: (id: string, reason: string) => httpClient.postUnwrapped<ServiceRequest>(`${REQUESTS}/${id}/no-action`, { reason }),
};

export const jobApi = {
  search: (params: JobOrderQuery) => httpClient.getUnwrapped<JobOrderPage>(JOBS, { params }),
  counts: () => httpClient.getUnwrapped<MaintenanceCounts>(`${JOBS}/counts`),
  get: (id: string) => httpClient.getUnwrapped<JobOrderDetail>(`${JOBS}/${id}`),
  save: (id: string | null, body: JobOrderRequest) => save<JobOrderDetail>(JOBS, id, body),
  saveLines: (id: string, lines: JobLineRequest[]) => httpClient.putUnwrapped<JobOrderDetail>(`${JOBS}/${id}/lines`, { lines }),
  setTask: (id: string, taskId: string, done: boolean) => httpClient.putUnwrapped<JobOrderDetail>(`${JOBS}/${id}/tasks/${taskId}`, undefined, { params: { done } }),
  approve: (id: string, note: string | null) => step(id, "approve", { note }),
  reject: (id: string, reason: string) => step(id, "reject", { reason }),
  cancel: (id: string, reason: string) => step(id, "cancel", { reason }),
  assign: (id: string, body: AssignRequest) => step(id, "assign", body),
  start: (id: string, body: StepRequest) => step(id, "start", body),
  hold: (id: string, body: HoldRequest) => step(id, "hold", body),
  resume: (id: string, body: StepRequest) => step(id, "resume", body),
  note: (id: string, note: string) => step(id, "notes", { note }),
  finish: (id: string, body: FinishRequest) => step(id, "finish", body),
  verify: (id: string, passed: boolean, note: string | null) => step(id, "verify", { passed, note }),
  charge: (id: string, body: ChargeRequest) => step(id, "charge", body),
  cancelCharge: (id: string, reason: string) => step(id, "charge/cancel", { reason }),
  printUrl: (id: string) => `${JOBS}/${id}/print`,
  daySheetUrl: (on: string, crewId?: string) => `${JOBS}/day-sheet?${new URLSearchParams({ on, ...(crewId ? { crewId } : {}) }).toString()}`,
};

export const maintenanceApi = {
  rules: () => httpClient.getUnwrapped<MaintenanceRules>(`${MAINTENANCE}/rules`),
  saveRules: (body: MaintenanceRules) => httpClient.putUnwrapped<MaintenanceRules>(`${MAINTENANCE}/rules`, body),
  problemTypes: () => httpClient.getUnwrapped<ProblemType[]>(`${MAINTENANCE}/problem-types`),
  saveProblemType: (id: string | null, body: ProblemTypeRequest) => save<ProblemType>(`${MAINTENANCE}/problem-types`, id, body),
  materials: () => httpClient.getUnwrapped<Material[]>(`${MAINTENANCE}/materials`),
  saveMaterial: (id: string | null, body: MaterialRequest) => save<Material>(`${MAINTENANCE}/materials`, id, body),
  units: () => httpClient.getUnwrapped<MaterialGroup[]>(`${MAINTENANCE}/units`),
  addUnit: (body: Pick<MaterialGroup, "code" | "name">) => save<MaterialGroup>(`${MAINTENANCE}/units`, null, body),
  materialCategories: () => httpClient.getUnwrapped<MaterialGroup[]>(`${MAINTENANCE}/material-categories`),
  addMaterialCategory: (body: Pick<MaterialGroup, "code" | "name">) => save<MaterialGroup>(`${MAINTENANCE}/material-categories`, null, body),
  crewCandidates: (search: string) => httpClient.getUnwrapped<CrewCandidates>(`${MAINTENANCE}/crew-candidates`, { params: { search: search || undefined } }),
  crews: () => httpClient.getUnwrapped<Crew[]>(`${MAINTENANCE}/crews`),
  saveCrew: (id: string | null, body: CrewRequest) => save<Crew>(`${MAINTENANCE}/crews`, id, body),
  assets: (params: AssetQuery) => httpClient.getUnwrapped<Asset[]>(`${MAINTENANCE}/assets`, { params }),
  asset: (id: string) => httpClient.getUnwrapped<Asset>(`${MAINTENANCE}/assets/${id}`),
  saveAsset: (id: string | null, body: AssetRequest) => save<Asset>(`${MAINTENANCE}/assets`, id, body),
  plans: () => httpClient.getUnwrapped<Plan[]>(`${MAINTENANCE}/plans`),
  savePlan: (id: string | null, body: PlanRequest) => save<Plan>(`${MAINTENANCE}/plans`, id, body),
  runPlans: () => httpClient.postUnwrapped<number>(`${MAINTENANCE}/plans/run`),
  interruptions: (params: InterruptionQuery) => httpClient.getUnwrapped<InterruptionPage>(`${MAINTENANCE}/interruptions`, { params }),
  saveInterruption: (id: string | null, body: InterruptionRequest) => save<Interruption>(`${MAINTENANCE}/interruptions`, id, body),
  interruptionReach: (zoneIds: string[]) => httpClient.getUnwrapped<InterruptionReach>(`${MAINTENANCE}/interruptions/email-reach?${new URLSearchParams(zoneIds.map((z) => ["zoneIds", z])).toString()}`),
  restore: (id: string, body: StepRequest) => httpClient.postUnwrapped<Interruption>(`${MAINTENANCE}/interruptions/${id}/restore`, body),
  cancelInterruption: (id: string, reason: string) => httpClient.postUnwrapped<Interruption>(`${MAINTENANCE}/interruptions/${id}/cancel`, { reason }),
  noticeUrl: (id: string) => `${MAINTENANCE}/interruptions/${id}/print`,
};

import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { jobApi, maintenanceApi, requestApi } from "../services/maintenance.api";
import type {
  AssetQuery, AssetRequest, AssignRequest, ChargeRequest, CrewRequest, FinishRequest, HoldRequest, InterruptionQuery, InterruptionRequest, JobLineRequest, JobOrderDetail, JobOrderQuery, JobOrderRequest,
  MaintenanceRules, MaterialRequest, PlanRequest, ProblemReport, ProblemTypeRequest, ServiceRequestQuery, SimilarQuery, StepRequest,
} from "../models/maintenance.model";

const KEY = ["waterworks", "maintenance"] as const;
/** What is late changes by itself, so the work lists ask again now and then. */
const REFRESH = 60_000;

// ── Reading ──────────────────────────────────────────────────────────────────────────────────────

export const useServiceRequests = (query: ServiceRequestQuery, enabled = true) =>
  useQuery({ queryKey: [...KEY, "requests", query], queryFn: () => requestApi.search(query), placeholderData: keepPreviousData, refetchInterval: REFRESH, enabled });
export const useServiceRequest = (id: string | undefined) => useQuery({ queryKey: [...KEY, "request", id], queryFn: () => requestApi.get(id!), enabled: !!id });
export const useSimilarProblems = (query: SimilarQuery, enabled: boolean) =>
  useQuery({ queryKey: [...KEY, "similar", query], queryFn: () => requestApi.similar(query), enabled, retry: false, staleTime: 0 });

export const useJobOrders = (query: JobOrderQuery, enabled = true) =>
  useQuery({ queryKey: [...KEY, "jobs", query], queryFn: () => jobApi.search(query), placeholderData: keepPreviousData, refetchInterval: REFRESH, enabled });
export const useJobOrder = (id: string | undefined) => useQuery({ queryKey: [...KEY, "job", id], queryFn: () => jobApi.get(id!), enabled: !!id });
export const useMaintenanceCounts = (enabled = true) => useQuery({ queryKey: [...KEY, "counts"], queryFn: jobApi.counts, enabled, refetchInterval: REFRESH });

export const useMaintenanceRules = () => useQuery({ queryKey: [...KEY, "rules"], queryFn: maintenanceApi.rules });
export const useProblemTypes = () => useQuery({ queryKey: [...KEY, "problem-types"], queryFn: maintenanceApi.problemTypes });
export const useMaterials = (enabled = true) => useQuery({ queryKey: [...KEY, "materials"], queryFn: maintenanceApi.materials, enabled });
export const useMaterialUnits = (enabled = true) => useQuery({ queryKey: [...KEY, "units"], queryFn: maintenanceApi.units, enabled });
export const useMaterialCategories = (enabled = true) => useQuery({ queryKey: [...KEY, "material-categories"], queryFn: maintenanceApi.materialCategories, enabled });
export const CREW_CANDIDATES_KEY = [...KEY, "crew-candidates"];
export const useCrewCandidates = (search: string, enabled = true) => useQuery({ queryKey: [...CREW_CANDIDATES_KEY, search], queryFn: () => maintenanceApi.crewCandidates(search), enabled, placeholderData: keepPreviousData });
export const useCrews = (enabled = true) => useQuery({ queryKey: [...KEY, "crews"], queryFn: maintenanceApi.crews, enabled });
export const useAssets = (query: AssetQuery = {}) => useQuery({ queryKey: [...KEY, "assets", query], queryFn: () => maintenanceApi.assets(query), placeholderData: keepPreviousData });
export const useAsset = (id: string | undefined) => useQuery({ queryKey: [...KEY, "asset", id], queryFn: () => maintenanceApi.asset(id!), enabled: !!id });
export const usePlans = () => useQuery({ queryKey: [...KEY, "plans"], queryFn: maintenanceApi.plans });
export const useInterruptions = (query: InterruptionQuery, enabled = true) =>
  useQuery({ queryKey: [...KEY, "interruptions", query], queryFn: () => maintenanceApi.interruptions(query), placeholderData: keepPreviousData, enabled, refetchInterval: REFRESH });
export const useInterruptionReach = (zoneIds: string[], enabled: boolean) =>
  useQuery({ queryKey: [...KEY, "interruption-reach", [...zoneIds].sort()], queryFn: () => maintenanceApi.interruptionReach(zoneIds), enabled: enabled && zoneIds.length > 0, placeholderData: keepPreviousData });

// ── Changing ─────────────────────────────────────────────────────────────────────────────────────

/** A step on a job also moves its requests, the counts and the consumer's page: all of it is asked again. */
function useChange<TVars, TResult>(run: (vars: TVars) => Promise<TResult>, also: string[] = []) {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: run,
    onSuccess: () => {
      for (const area of ["maintenance", "consumers", ...also]) void queryClient.invalidateQueries({ queryKey: ["waterworks", area] });
    },
  });
}

export const useReportProblem = () => useChange((v: { id: string | null; body: ProblemReport }) => requestApi.save(v.id, v.body));
export const useAcknowledge = () => useChange((id: string) => requestApi.acknowledge(id));
export const useAttachRequest = () => useChange((v: { id: string; jobOrderId: string }) => requestApi.attach(v.id, v.jobOrderId));
export const useMarkDuplicate = () => useChange((v: { id: string; ofId: string }) => requestApi.duplicate(v.id, v.ofId));
export const useCloseWithoutAction = () => useChange((v: { id: string; reason: string }) => requestApi.noAction(v.id, v.reason));

/** The answer is the whole job, so its page shows the step at once. */
function useJobStep<TBody>(run: (id: string, body: TBody) => Promise<JobOrderDetail>, also: string[] = []) {
  const queryClient = useQueryClient();
  return useChange(async (v: { id: string; body: TBody }) => {
    const detail = await run(v.id, v.body);
    queryClient.setQueryData([...KEY, "job", v.id], detail);
    return detail;
  }, also);
}

export const useSaveJob = () => useChange((v: { id: string | null; body: JobOrderRequest }) => jobApi.save(v.id, v.body), ["approvals"]);
export const useSaveJobLines = () => useJobStep<JobLineRequest[]>(jobApi.saveLines, ["approvals"]);
export const useSetJobTask = () => useJobStep<{ taskId: string; done: boolean }>((id, b) => jobApi.setTask(id, b.taskId, b.done));
export const useApproveJob = () => useJobStep<string | null>(jobApi.approve, ["approvals"]);
export const useRejectJob = () => useJobStep<string>(jobApi.reject, ["approvals"]);
export const useCancelJob = () => useJobStep<string>(jobApi.cancel, ["approvals"]);
export const useAssignJob = () => useJobStep<AssignRequest>(jobApi.assign);
export const useStartJob = () => useJobStep<StepRequest>(jobApi.start);
export const useHoldJob = () => useJobStep<HoldRequest>(jobApi.hold);
export const useResumeJob = () => useJobStep<StepRequest>(jobApi.resume);
export const useJobNote = () => useJobStep<string>(jobApi.note);
/** May replace the meter, which settles the readings no bill had used yet. */
export const useFinishJob = () => useJobStep<FinishRequest>(jobApi.finish, ["meters", "readings"]);
export const useVerifyJob = () => useJobStep<{ passed: boolean; note: string | null }>((id, b) => jobApi.verify(id, b.passed, b.note));
export const useChargeJob = () => useJobStep<ChargeRequest>(jobApi.charge);
export const useCancelJobCharge = () => useJobStep<string>(jobApi.cancelCharge);

export const useSaveMaintenanceRules = () => useChange((body: MaintenanceRules) => maintenanceApi.saveRules(body));
export const useSaveProblemType = () => useChange((v: { id: string | null; body: ProblemTypeRequest }) => maintenanceApi.saveProblemType(v.id, v.body));
export const useSaveMaterial = () => useChange((v: { id: string | null; body: MaterialRequest }) => maintenanceApi.saveMaterial(v.id, v.body));
export const useAddUnit = () => useChange(maintenanceApi.addUnit);
export const useAddMaterialCategory = () => useChange(maintenanceApi.addMaterialCategory);
export const useSaveCrew = () => useChange((v: { id: string | null; body: CrewRequest }) => maintenanceApi.saveCrew(v.id, v.body));
export const useSaveAsset = () => useChange((v: { id: string | null; body: AssetRequest }) => maintenanceApi.saveAsset(v.id, v.body));
export const useSavePlan = () => useChange((v: { id: string | null; body: PlanRequest }) => maintenanceApi.savePlan(v.id, v.body));
export const useRunPlans = () => useChange<void, number>(() => maintenanceApi.runPlans());
export const useSaveInterruption = () => useChange((v: { id: string | null; body: InterruptionRequest }) => maintenanceApi.saveInterruption(v.id, v.body));
export const useRestoreWater = () => useChange((v: { id: string; body: StepRequest }) => maintenanceApi.restore(v.id, v.body));
export const useCancelInterruption = () => useChange((v: { id: string; reason: string }) => maintenanceApi.cancelInterruption(v.id, v.reason));

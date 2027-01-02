import { useQuery } from "@tanstack/react-query";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { STRUCTURE_QUERY_KEY } from "@/app/modules/structure/hooks/use-structure-queries";
import { structureApi } from "@/app/modules/structure/services/structure.api";
import { useAssets, useCrews, useFieldPeople, useProblemTypes } from "./use-maintenance-queries";

interface Choice { value: string; label: string }
/** The active rows, and the one already chosen though it is no longer active. */
const activeOr = <T extends { id: string; isActive: boolean }>(rows: T[] | undefined, chosen: string | null | undefined) => (rows ?? []).filter((r) => r.isActive || r.id === chosen);

/** The zones, for someone who may see them. Others leave the zone out: it comes from the consumer or the asset. */
export function useZoneChoices(): { allowed: boolean; options: Choice[] } {
  const allowed = useHasPermission("waterworks:Structure:View");
  const { data } = useQuery({ queryKey: [...STRUCTURE_QUERY_KEY, "zones", null], queryFn: () => structureApi.zones(), enabled: allowed });
  return { allowed, options: (data ?? []).map((z) => ({ value: z.id, label: `${z.name} · ${z.barangayName}` })) };
}

export const useProblemTypeChoices = (chosen?: string | null): Choice[] => activeOr(useProblemTypes().data, chosen).map((t) => ({ value: t.id, label: t.name }));
export const useAssetChoices = (chosen?: string | null): Choice[] => activeOr(useAssets({ all: true }).data, chosen).map((a) => ({ value: a.id, label: `${a.code} · ${a.name}` }));
export const useCrewChoices = (chosen?: string | null, enabled = true): Choice[] => activeOr(useCrews(enabled).data, chosen).map((c) => ({ value: c.id, label: c.name }));
export const usePeopleChoices = (enabled = true): Choice[] => (useFieldPeople(enabled).data ?? []).map((p) => ({ value: p.userId, label: p.name }));

import { authStorage } from "@onepunch/core/auth/auth-storage";
import type { ImportKind } from "../constants/import-kinds";

/** Holds every permission this import takes, as the API asks. */
export const mayImport = (kind: ImportKind) => [kind.permission, ...(kind.alsoNeeds ?? [])].every((p) => authStorage.hasAnyPermission(p));

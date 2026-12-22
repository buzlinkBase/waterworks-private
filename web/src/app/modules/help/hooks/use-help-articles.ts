import { authStorage } from "@onepunch/core/auth/auth-storage";
import { useAuthUser } from "@onepunch/core/auth/use-auth-user";
import { HELP_ARTICLES } from "../content";
import type { HelpArticle } from "../models/help-article.model";
import { visibleArticles } from "../services/help-registry";

/** The guides the signed-in person may see: only those about screens their role can open. Re-filters when their roles change. */
export function useHelpArticles(): HelpArticle[] {
  useAuthUser(); // re-renders on a roles-changed token refresh
  return visibleArticles(HELP_ARTICLES, (...codes) => authStorage.hasAnyPermission(...codes));
}

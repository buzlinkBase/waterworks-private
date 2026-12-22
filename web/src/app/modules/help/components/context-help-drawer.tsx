import { ContextHelpDrawer as SharedContextHelpDrawer } from "@onepunch/ui/help/context-help-drawer";
import { useHelpArticles } from "../hooks/use-help-articles";
import { HELP_AUDIENCES } from "../services/help-registry";

/** The header ? button's drawer: the guide for the screen you're on, with Water Works' guides. */
export function ContextHelpDrawer({ open, onClose }: { open: boolean; onClose: () => void }) {
  const articles = useHelpArticles();
  return <SharedContextHelpDrawer open={open} onClose={onClose} articles={articles} audiences={HELP_AUDIENCES} />;
}

import { HelpCenter as SharedHelpCenter } from "@onepunch/ui/help/help-center";
import { PageHeader } from "@/shared/components/page-header";
import { useHelpArticles } from "../hooks/use-help-articles";
import { HELP_AUDIENCES } from "../services/help-registry";

/** Water Works' user manual: guides by audience, searchable, showing only what the reader's role can use. */
export default function HelpCenter() {
  const articles = useHelpArticles();
  return <SharedHelpCenter articles={articles} audiences={HELP_AUDIENCES} title={<PageHeader title="Help Center" subtitle="Guides for setting up and running your water billing, written for each role." />} />;
}

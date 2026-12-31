import { useState, type ReactNode } from "react";
import { SectionNav, type SectionNavGroup } from "@onepunch/ui/components/section-nav/section-nav";
import { useIsMobile } from "@onepunch/ui/hooks/use-is-mobile";

interface SectionLayoutProps {
  groups: SectionNavGroup[];
  /** Content of each section, keyed like the groups' items. */
  panes: Record<string, ReactNode>;
  active: string;
  onChange: (key: string) => void;
}

/** A setup page's sections with the list beside them, as in Settings. A section stays mounted once opened, so unsaved changes survive a switch. */
export function SectionLayout({ groups, panes, active, onChange }: SectionLayoutProps) {
  const isMobile = useIsMobile();
  const [opened, setOpened] = useState<string[]>([active]);
  if (!opened.includes(active)) setOpened([...opened, active]);
  const sections = groups.flatMap((g) => g.items);
  return (
    <div className="flex flex-col gap-4 md:flex-row md:items-start">
      <SectionNav groups={groups} active={active} isMobile={isMobile} onChange={onChange} />
      <div className="min-w-0 flex-1">
        {sections.filter((s) => opened.includes(s.key)).map((s) => <div key={s.key} hidden={s.key !== active}>{panes[s.key]}</div>)}
      </div>
    </div>
  );
}

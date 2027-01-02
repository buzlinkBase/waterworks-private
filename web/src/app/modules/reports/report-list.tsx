import { useState } from "react";
import { Card, Empty, Input } from "antd";
import { Link, useNavigate, useSearch } from "@tanstack/react-router";
import { PageHeader } from "@/shared/components/page-header";
import { SectionLayout } from "@/shared/components/section-layout";
import { REPORT_SECTIONS, searchReports, type ReportPage, type ReportSection } from "./report-pages.const";
import { useReportCatalog } from "./use-report-catalog";

type Describe = (key: string) => string | undefined;

function Reports({ reports, describe }: { reports: ReportPage[]; describe: Describe }) {
  return (
    <ul className="m-0 grid list-none gap-x-6 p-0 lg:grid-cols-2">
      {reports.map((r) => (
        <li key={r.key} className="border-0 border-b border-solid border-(--ant-color-border-secondary) py-3">
          <Link to="/reports/$key" params={{ key: r.key }} className="font-medium">{r.label}</Link>
          <div className="text-gray-500">{describe(r.key)}</div>
        </li>
      ))}
    </ul>
  );
}

function Section({ section, describe }: { section: ReportSection; describe: Describe }) {
  const headings = [...new Set(section.reports.map((r) => r.heading))];
  return (
    <Card title={section.label}>
      <div className="flex flex-col gap-6">
        {headings.map((h) => (
          <section key={h ?? ""}>
            {h && <h4 className="mt-0 mb-1">{h}</h4>}
            <Reports reports={section.reports.filter((r) => r.heading === h)} describe={describe} />
          </section>
        ))}
      </div>
    </Card>
  );
}

/** Every report by section, with what it shows. The section is in the address, so Back from a report returns to it. */
export default function ReportListPage() {
  const navigate = useNavigate();
  const { section } = useSearch({ strict: false }) as { section?: string };
  const active = (REPORT_SECTIONS.find((s) => s.label === section) ?? REPORT_SECTIONS[0]).label;
  const [search, setSearch] = useState("");
  const { data: catalog } = useReportCatalog();
  const describe: Describe = (key) => catalog?.find((c) => c.key === key)?.description;
  const found = search.trim() ? searchReports(search, describe) : null;
  return (
    <>
      <PageHeader title="All reports" subtitle="Choose a section or search. Pin the ones you use often with the star beside their name."
        actions={<Input.Search allowClear autoFocus className="w-72!" aria-label="Search reports" placeholder="Search reports" value={search} onChange={(e) => setSearch(e.target.value)} />} />
      {found ? (
        <div className="flex flex-col gap-4">
          {found.map((s) => <Section key={s.label} section={s} describe={describe} />)}
          {found.length === 0 && <Card><Empty image={Empty.PRESENTED_IMAGE_SIMPLE} description="No report matches." /></Card>}
        </div>
      ) : (
        <SectionLayout groups={[{ title: "Reports", items: REPORT_SECTIONS.map((s) => ({ key: s.label, label: s.label })) }]} active={active}
          onChange={(key) => void navigate({ to: "/reports", search: { section: key } as never, replace: true })}
          panes={Object.fromEntries(REPORT_SECTIONS.map((s) => [s.label, <Section key={s.label} section={s} describe={describe} />]))} />
      )}
    </>
  );
}

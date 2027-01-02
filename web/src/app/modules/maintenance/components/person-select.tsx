import { useState } from "react";
import { Select, Typography } from "antd";
import { useQueryClient } from "@tanstack/react-query";
import { productUrl } from "@onepunch/core/products/products";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { OfferAdd, WithAdd } from "@/shared/components/with-add";
import { CREW_CANDIDATES_KEY, useCrewCandidates } from "../hooks/use-maintenance-queries";
import type { CrewCandidate, Person } from "../models/maintenance.model";

const keyOf = (p: Pick<CrewCandidate, "employeeId" | "userId">) => p.employeeId ?? p.userId ?? "";

interface Props {
  /** Who is chosen. Leave it empty to hand each one over and clear the box for the next. */
  value?: Person | null;
  onChange: (person: Person | null) => void;
  /** People not to offer. */
  taken?: Pick<Person, "employeeId" | "userId">[];
  placeholder: string;
}

/** Finds someone among the company's employees in Admin. */
export function PersonSelect({ value = null, onChange, taken = [], placeholder }: Props) {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const { data, isFetching } = useCrewCandidates(search);
  const isTaken = (p: CrewCandidate) => taken.some((t) => (!!p.employeeId && t.employeeId === p.employeeId) || (!!p.userId && t.userId === p.userId));
  const found: CrewCandidate[] = (data?.people ?? []).filter((p) => !isTaken(p));
  // Someone who left, or isn't among the first found, is still shown by name.
  const people = value && !search && !found.some((p) => keyOf(p) === keyOf(value)) ? [{ ...value, employeeNo: null }, ...found] : found;

  // Employees are added in Admin: it opens in a new tab so this dialog stays as it is, and the list is read again on coming back.
  const admin = productUrl("admin", "/employees");
  const openAdmin = () => {
    window.addEventListener("focus", () => void queryClient.invalidateQueries({ queryKey: CREW_CANDIDATES_KEY }), { once: true });
    window.open(admin, "_blank", "noopener,noreferrer");
  };
  return (
    <>
      <WithAdd add={admin && <PermissionGate permission="Workforce Setup:Create"><OfferAdd label="Add an employee in Admin" open={openAdmin} /></PermissionGate>}>
        <Select allowClear showSearch filterOption={false} loading={isFetching} placeholder={placeholder} value={value && { value: keyOf(value), label: value.name }} labelInValue searchValue={search} onSearch={setSearch}
          notFoundContent={isFetching ? "Looking…" : "No one found."}
          options={people.map((p) => ({ value: keyOf(p), label: p.name, detail: [p.employeeNo ?? (p.employeeId ? null : "Not in the employee list"), p.userId ? "Signs in" : null].filter(Boolean).join(" · ") }))}
          optionRender={({ data: o }) => <div className="min-w-0"><div className="truncate">{o.label}</div>{o.detail && <Typography.Text type="secondary" className="text-xs!">{o.detail}</Typography.Text>}</div>}
          onChange={(chosen: { value: string; label: string } | null | undefined) => { const who = people.find((p) => keyOf(p) === chosen?.value); if (who || !chosen) onChange(who ?? null); setSearch(""); }} />
      </WithAdd>
      {data?.note && <Typography.Text type="warning">{data.note}</Typography.Text>}
    </>
  );
}

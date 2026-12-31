import { useState } from "react";
import { Select } from "antd";
import { useQueryClient } from "@tanstack/react-query";
import { withCompany } from "@onepunch/core/auth/adopt-company-from-url";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { OfferAdd, WithAdd } from "@/shared/components/with-add";
import { CONSUMER_QUERY_KEY, useConsumers } from "../hooks/use-consumer-queries";

interface Props {
  value?: string | null;
  onChange?: (id: string | null) => void;
  /** Shown for a value that is not in the search results (the consumer already chosen). */
  initialLabel?: string;
  disabled?: boolean;
  className?: string;
  /** Offers "Add new consumer" above the results, where a record is being entered. Filters leave it out. */
  addable?: boolean;
}

/** Finds a consumer by typing part of the name or account number. */
export function ConsumerSelect({ value, onChange, initialLabel, disabled, className, addable }: Props) {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const { data, isFetching } = useConsumers({ search: search || undefined, page: 1, pageSize: 20 });
  const options = (data?.items ?? []).map((c) => ({ value: c.id, label: `${c.accountNo} · ${c.name}` }));
  if (value && initialLabel && !options.some((o) => o.value === value)) options.unshift({ value, label: initialLabel });

  const select = (
    <Select
      className={className} showSearch filterOption={false} allowClear disabled={disabled} loading={isFetching}
      placeholder="Search a name or account number" value={value ?? undefined}
      onSearch={setSearch} onChange={(v) => onChange?.(v ?? null)} options={options}
    />
  );
  if (!addable) return select;

  // The consumer form is a page of its own: it opens in a new tab so this form stays as it is.
  const openForm = () => {
    window.addEventListener("focus", () => void queryClient.invalidateQueries({ queryKey: CONSUMER_QUERY_KEY }), { once: true });
    window.open(withCompany(`${window.location.origin}/consumers/new`, authStorage.getUser()?.tenantId), "_blank", "noopener,noreferrer");
  };
  return (
    <WithAdd add={<PermissionGate permission="waterworks:Consumer:Create"><OfferAdd label="Add new consumer" open={openForm} /></PermissionGate>}>
      {select}
    </WithAdd>
  );
}

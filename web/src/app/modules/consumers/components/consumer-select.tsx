import { useState } from "react";
import { Select, Typography } from "antd";
import { useQueryClient } from "@tanstack/react-query";
import { withCompany } from "@onepunch/core/auth/adopt-company-from-url";
import { authStorage } from "@onepunch/core/auth/auth-storage";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { OfferAdd, WithAdd } from "@/shared/components/with-add";
import type { ConsumerState } from "../models/consumer.model";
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
  /** Accounts that can't be chosen here. */
  excludeIds?: string[];
  /** Only consumers in this state. */
  state?: ConsumerState;
}

/** Finds a consumer by name, account, address or meter. The address and meter tell apart two accounts under one name. */
export function ConsumerSelect({ value, onChange, initialLabel, disabled, className, addable, excludeIds, state }: Props) {
  const queryClient = useQueryClient();
  const [search, setSearch] = useState("");
  const { data, isFetching } = useConsumers({ search: search || undefined, state, page: 1, pageSize: 20 });
  const options: { value: string; label: string; detail?: string }[] = (data?.items ?? []).filter((c) => !excludeIds?.includes(c.id)).map((c) => ({
    value: c.id, label: `${c.accountNo} · ${c.name}`,
    detail: [c.address ?? `${c.barangayName}, ${c.zoneName}`, c.meterNo ? `Meter ${c.meterNo}` : "No meter", c.state !== "Active" && c.state].filter(Boolean).join(" · "),
  }));
  if (value && initialLabel && !options.some((o) => o.value === value)) options.unshift({ value, label: initialLabel });

  const select = (
    <Select
      className={className} showSearch filterOption={false} allowClear disabled={disabled} loading={isFetching}
      placeholder="Name, account, address or meter no." value={value ?? undefined}
      onSearch={setSearch} onChange={(v) => onChange?.(v ?? null)} options={options}
      optionRender={({ data: option }) => (
        <div className="min-w-0">
          <div className="truncate">{option.label}</div>
          {option.detail && <Typography.Text type="secondary" ellipsis className="text-xs!">{option.detail}</Typography.Text>}
        </div>
      )}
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

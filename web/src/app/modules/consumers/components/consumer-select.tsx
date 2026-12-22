import { useState } from "react";
import { Select } from "antd";
import { useConsumers } from "../hooks/use-consumer-queries";

interface Props {
  value?: string | null;
  onChange?: (id: string | null) => void;
  /** Shown for a value that is not in the search results (the consumer already chosen). */
  initialLabel?: string;
  disabled?: boolean;
  className?: string;
}

/** Finds a consumer by typing part of the name or account number. */
export function ConsumerSelect({ value, onChange, initialLabel, disabled, className }: Props) {
  const [search, setSearch] = useState("");
  const { data, isFetching } = useConsumers({ search: search || undefined, page: 1, pageSize: 20 });
  const options = (data?.items ?? []).map((c) => ({ value: c.id, label: `${c.accountNo} · ${c.name}` }));
  if (value && initialLabel && !options.some((o) => o.value === value)) options.unshift({ value, label: initialLabel });

  return (
    <Select
      className={className} showSearch filterOption={false} allowClear disabled={disabled} loading={isFetching}
      placeholder="Search a name or account number" value={value ?? undefined}
      onSearch={setSearch} onChange={(v) => onChange?.(v ?? null)} options={options}
    />
  );
}

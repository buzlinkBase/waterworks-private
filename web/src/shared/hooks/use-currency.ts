import { useCompanyDetails } from "@onepunch/core/company/use-company-details";

/** The currency set for the company in Admin (PHP until it loads or when none is set). */
export function useCurrency(): string {
  const { data } = useCompanyDetails();
  return data?.currency || "PHP";
}

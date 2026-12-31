import { Alert, Typography } from "antd";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatDate, formatMoney } from "@/shared/utils/format";
import type { PaymentPromise } from "../models/disconnection.model";
import { CancelPromiseButton } from "./cancel-promise-button";
import { PromiseStatusTag } from "./promise-status";

const EARLIER_SHOWN = 5;

/** A consumer's promises to pay: the one that holds the disconnection, then the earlier ones. */
export function ConsumerPromises({ promises }: { promises: PaymentPromise[] }) {
  const currency = useCurrency();
  const current = promises.find((p) => p.holds);
  const earlier = promises.filter((p) => p !== current).slice(0, EARLIER_SHOWN);
  if (promises.length === 0) return null;
  return (
    <div className="mt-4 flex flex-col gap-3">
      {current && (
        <Alert type="info" showIcon
          message={`Promised to pay ${formatMoney(current.amount, currency)} by ${formatDate(current.promisedOn)}`}
          description={
            <div className="flex flex-col items-start gap-1">
              <span>{current.status === "Kept" ? "Paid as promised." : "Not listed for disconnection until that day has passed."}</span>
              {current.status !== "Kept" && current.paid > 0 && <span>Paid {formatMoney(current.paid, currency)} so far.</span>}
              {current.note && <span>{current.note}</span>}
              <CancelPromiseButton id={current.id} />
            </div>
          } />
      )}
      {earlier.length > 0 && (
        <div>
          <Typography.Text strong>Earlier promises to pay</Typography.Text>
          {earlier.map((p) => (
            <div key={p.id} className="mt-1 flex flex-wrap items-center gap-2">
              <span>{formatMoney(p.amount, currency)} by {formatDate(p.promisedOn)}</span><PromiseStatusTag status={p.status} />
            </div>
          ))}
        </div>
      )}
    </div>
  );
}

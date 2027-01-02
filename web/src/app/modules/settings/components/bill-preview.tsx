import { useEffect, useState } from "react";
import { Alert, Card, Drawer, Spin, Typography } from "antd";
import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { BILLING_QUERY_KEY } from "@/app/modules/billing/hooks/use-billing-queries";
import { billingApi } from "@/app/modules/billing/services/billing.api";
import type { BillSettings } from "@/app/modules/billing/models/billing.model";

const TYPING_PAUSE = 500;
const ALT = "Sample Statement of Account with your lines marked";

const toDataUrl = (blob: Blob) => new Promise<string>((resolve, reject) => {
  const reader = new FileReader();
  reader.onload = () => resolve(reader.result as string);
  reader.onerror = () => reject(reader.error ?? new Error("The picture could not be read."));
  reader.readAsDataURL(blob);
});

/** A sample Statement of Account with the lines as typed, saved or not. The API draws it with the code that prints the real one. */
export function BillPreview({ header, footer, notice }: BillSettings) {
  const typed = JSON.stringify({ header: header || null, footer: footer || null, notice: notice || null });
  const [enlarged, setEnlarged] = useState(false);
  const [settled, setSettled] = useState(typed);
  useEffect(() => {
    const timer = setTimeout(() => setSettled(typed), TYPING_PAUSE);
    return () => clearTimeout(timer);
  }, [typed]);

  const { data, isFetching, isError } = useQuery({
    queryKey: [...BILLING_QUERY_KEY, "settings-preview", settled],
    queryFn: async ({ signal }) => toDataUrl(await billingApi.previewSettings(JSON.parse(settled) as BillSettings, signal)),
    placeholderData: keepPreviousData, staleTime: Infinity, gcTime: 60_000, retry: false,
  });

  return (
    <Card size="small" title="Preview" extra={<Typography.Text type="secondary">Sample figures, not a real bill</Typography.Text>}>
      <Typography.Paragraph type="secondary">Your lines are marked in yellow here only. Click the page to enlarge it.</Typography.Paragraph>
      {isError
        ? <Alert type="warning" showIcon message="The preview could not be made." description="You can still save your lines." />
        : (
          <Spin spinning={isFetching}>
            <div className="min-h-64 border border-solid border-gray-200 bg-white">
              {data && (
                <button type="button" aria-label="Enlarge the sample bill" className="block w-full cursor-zoom-in border-0 bg-transparent p-0" onClick={() => setEnlarged(true)}>
                  <img src={data} alt={ALT} className="block w-full" />
                </button>
              )}
            </div>
          </Spin>
        )}
      {/* The whole screen, and scrolled: fitted to the screen's height, the page would be smaller than in the card. */}
      <Drawer open={enlarged && !!data} title="Sample bill" placement="bottom" size="100%" onClose={() => setEnlarged(false)} classNames={{ body: "bg-(--ant-color-bg-layout)" }}>
        <img src={data} alt={ALT} className="mx-auto block w-full max-w-[1200px] bg-white shadow-md" />
      </Drawer>
    </Card>
  );
}

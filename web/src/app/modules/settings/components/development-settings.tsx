import { useState } from "react";
import { Alert, Card, Input, Modal, Typography } from "antd";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { errorText } from "@/app/modules/charges/components/step-modal";
import { useCompanyDetails } from "@onepunch/core/company/use-company-details";
import { DEVELOPMENT_TOOLS_QUERY_KEY } from "@/app/modules/location/hooks/use-location-queries";
import { locationApi } from "@/app/modules/location/services/location.api";
import { SETTINGS_EDIT } from "../models/settings.model";

const CONFIRM = "PURGE";

/** Shown only while the server allows the purge (see usePurgeEnabled). */
export function DevelopmentSettings() {
  const queryClient = useQueryClient();
  const { data: company } = useCompanyDetails();
  const canEdit = useHasPermission(SETTINGS_EDIT);
  const [open, setOpen] = useState(false);
  const [typed, setTyped] = useState("");
  const reset = useMutation({
    mutationFn: locationApi.purgeAndReseed,
    // All but the answer that shows this section, so the result stays on screen.
    onSuccess: async () => { close(); await queryClient.resetQueries({ predicate: (q) => q.queryKey[1] !== DEVELOPMENT_TOOLS_QUERY_KEY[1] }); },
  });
  const close = () => { setOpen(false); setTyped(""); };
  const where = company?.name ?? "this location";

  return (
    <Card size="small" title="Purge data and reseed">
      <Typography.Paragraph>
        Deletes everything {where} has in Water Works: consumers, meters, readings, bills, payments, rates, charges and settings. Then it gets the starting data of a new location. Other locations are not touched.
      </Typography.Paragraph>
      {reset.isSuccess && <Alert className="mb-4!" type="success" showIcon message={`${reset.data.deleted.toLocaleString()} rows deleted. The location has its starting data again.`} />}
      <Button danger disabled={!canEdit} onClick={() => { reset.reset(); setOpen(true); }}>Purge and reseed</Button>
      <Modal open={open} title={`Delete all data of ${where}?`} okText="Purge and reseed" onCancel={close} confirmLoading={reset.isPending}
        okButtonProps={{ danger: true, disabled: typed !== CONFIRM }} onOk={() => reset.mutate()}>
        {reset.isError && <Alert className="mb-4!" type="error" showIcon message={errorText(reset.error)} />}
        <Typography.Paragraph>This can't be undone. Type {CONFIRM} to go on.</Typography.Paragraph>
        <Input aria-label={`Type ${CONFIRM} to go on`} value={typed} onChange={(e) => setTyped(e.target.value)} />
      </Modal>
    </Card>
  );
}

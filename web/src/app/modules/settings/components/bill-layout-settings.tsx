import { Alert, Card, Col, Form, Row, Typography } from "antd";
import { zodResolver } from "@hookform/resolvers/zod";
import { useForm, useWatch } from "react-hook-form";
import { z } from "zod";
import { useCompanyDetails } from "@onepunch/core/company/use-company-details";
import { Button } from "@onepunch/ui/components/button/button";
import { useHasPermission } from "@onepunch/core/hooks/use-has-permission";
import { TextAreaField } from "@/shared/components/form-fields";
import { useBillSettings, useSaveBillSettings } from "@/app/modules/billing/hooks/use-billing-queries";
import { BillPreview } from "./bill-preview";
import { SETTINGS_EDIT } from "../models/settings.model";

const schema = z.object({
  header: z.string().trim().max(500, "At most 500 characters").nullable(),
  footer: z.string().trim().max(500, "At most 500 characters").nullable(),
  notice: z.string().trim().max(500, "At most 500 characters").nullable(),
});
type Values = z.infer<typeof schema>;

/** The lines the Statement of Account carries besides its figures. */
export function BillLayoutSettings() {
  const { data, isLoading } = useBillSettings();
  if (isLoading || !data) return <Card size="small" title="Lines on the bill" loading />;
  return <BillLayoutForm key="loaded" initial={{ header: data.header, footer: data.footer, notice: data.notice }} />;
}

function BillLayoutForm({ initial }: { initial: Values }) {
  const { data: company } = useCompanyDetails();
  const save = useSaveBillSettings();
  const canEdit = useHasPermission(SETTINGS_EDIT);
  const { control, handleSubmit, formState } = useForm<Values>({ resolver: zodResolver(schema), defaultValues: initial });
  const [header, footer, notice] = useWatch({ control, name: ["header", "footer", "notice"] });
  const submit = handleSubmit(async (values) => {
    await save.mutateAsync({ header: values.header || null, footer: values.footer || null, notice: values.notice || null });
  });

  return (
    <>
      <Alert className="mb-4!" type="info" showIcon
        message="Name, address and the company's other details come from Admin."
        description={<>Bills print <strong>{company?.name ?? "the company name"}</strong> at the top. Change it in Admin's company details; add the lines below it here.</>} />
      <Row gutter={[16, 16]}>
        <Col xs={24} xl={11}>
          <Form layout="vertical" disabled={!canEdit} onFinish={() => void submit()}>
            <Card size="small" title="Lines on the bill">
              <TextAreaField control={control} name="header" label="Under the name" rows={2} maxLength={500}
                hint="For example the office address and contact numbers." />
              <TextAreaField control={control} name="notice" label="Under the customer's details" rows={2} maxLength={500}
                hint="For example the email for proof of payment and for complaints." />
              <TextAreaField control={control} name="footer" label="At the foot of the statement" rows={3} maxLength={500}
                hint="For example where and how to pay." />
            </Card>
            {canEdit && <Button className="mt-4" type="primary" htmlType="submit" loading={save.isPending || formState.isSubmitting}>Save</Button>}
            {save.isSuccess && <Typography.Text type="success" className="ml-3">Saved</Typography.Text>}
          </Form>
        </Col>
        <Col xs={24} xl={13}>
          <BillPreview header={header} footer={footer} notice={notice} />
        </Col>
      </Row>
    </>
  );
}

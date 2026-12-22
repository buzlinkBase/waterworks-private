import { Alert, Card, Form, Spin, Typography } from "antd";
import { zodResolver } from "@hookform/resolvers/zod";
import { useForm } from "react-hook-form";
import { z } from "zod";
import { useCompanyDetails } from "@onepunch/core/company/use-company-details";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { TextAreaField } from "@/shared/components/form-fields";
import { useBillSettings, useSaveBillSettings } from "../hooks/use-billing-queries";

const schema = z.object({
  header: z.string().trim().max(500, "At most 500 characters").nullable(),
  footer: z.string().trim().max(500, "At most 500 characters").nullable(),
  notice: z.string().trim().max(500, "At most 500 characters").nullable(),
});
type Values = z.infer<typeof schema>;

export default function BillLayout() {
  const { data, isLoading } = useBillSettings();
  if (isLoading || !data) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  return <BillLayoutForm key="loaded" initial={{ header: data.header, footer: data.footer, notice: data.notice }} />;
}

function BillLayoutForm({ initial }: { initial: Values }) {
  const { data: company } = useCompanyDetails();
  const save = useSaveBillSettings();
  const { control, handleSubmit, formState } = useForm<Values>({ resolver: zodResolver(schema), defaultValues: initial });
  const submit = handleSubmit(async (values) => {
    await save.mutateAsync({ header: values.header || null, footer: values.footer || null, notice: values.notice || null });
  });

  return (
    <>
      <PageHeader title="Bill layout" subtitle="The lines the Statement of Account carries besides its figures." />
      <Alert className="mb-4 max-w-3xl" type="info" showIcon
        message="Name, address and the company's other details come from Admin."
        description={<>Bills print <strong>{company?.name ?? "the company name"}</strong> at the top. Change it in Admin's company details; add the lines below it here.</>} />
      <Card className="max-w-3xl">
        <Form layout="vertical" onFinish={() => void submit()}>
          <TextAreaField control={control} name="header" label="Under the name" rows={2} maxLength={500}
            hint="For example the office address and contact numbers." />
          <TextAreaField control={control} name="notice" label="Under the customer's details" rows={2} maxLength={500}
            hint="For example the email for proof of payment and for complaints." />
          <TextAreaField control={control} name="footer" label="At the foot of the statement" rows={3} maxLength={500}
            hint="For example where and how to pay." />
          <PermissionGate permission="waterworks:Location Settings:Edit">
            <Button type="primary" htmlType="submit" loading={save.isPending || formState.isSubmitting}>Save</Button>
          </PermissionGate>
          {save.isSuccess && <Typography.Text type="success" className="ml-3">Saved</Typography.Text>}
        </Form>
      </Card>
    </>
  );
}

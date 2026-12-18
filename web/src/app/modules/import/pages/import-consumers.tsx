import { useMemo, useState } from "react";
import { Alert, Card, Checkbox, Col, DatePicker, Descriptions, Result, Row, Statistic, Steps, Table, Tag, Typography, Upload } from "antd";
import { CheckCircleOutlined, DownloadOutlined, InboxOutlined } from "@ant-design/icons";
import { useNavigate } from "@tanstack/react-router";
import dayjs from "dayjs";
import { Button } from "@onepunch/ui/components/button/button";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { useCommitImport, usePreviewImport } from "../hooks/use-import-mutations";
import type { ImportPreview, ImportResult, ImportRowProblem } from "../models/import.model";
import { COLUMNS, readSpreadsheet, templateCsv, type ParsedFile } from "../utils/parse-file";

const { Paragraph, Text } = Typography;

function downloadTemplate() {
  const url = URL.createObjectURL(new Blob(["\uFEFF" + templateCsv()], { type: "text/csv;charset=utf-8" }));
  const link = document.createElement("a");
  link.href = url;
  link.download = "water-works-consumers-template.csv";
  link.click();
  URL.revokeObjectURL(url);
}

function ProblemTable({ problems, truncated }: { problems: ImportRowProblem[]; truncated: boolean }) {
  if (problems.length === 0) return null;
  return (
    <>
      <Table<ImportRowProblem>
        rowKey="row" size="small" dataSource={problems} pagination={{ pageSize: 10, hideOnSinglePage: true }}
        columns={[
          { title: "Line", dataIndex: "row", width: 70 },
          { title: "Account", dataIndex: "account", width: 120, render: (v: string | null) => v ?? "—" },
          { title: "Name", dataIndex: "name", width: 180, render: (v: string | null) => v ?? "—" },
          {
            title: "What to fix", key: "msg",
            render: (_, p) => (
              <div className="flex flex-col gap-1">
                {p.errors.map((e) => <Text key={e} type="danger">{e}</Text>)}
                {p.warnings.map((w) => <Text key={w} type="warning">{w}</Text>)}
              </div>
            ),
          },
        ]}
      />
      {truncated && <Text type="secondary">Only the first problems are shown. Fix these and check the file again.</Text>}
    </>
  );
}

export default function ImportConsumers() {
  const navigate = useNavigate();
  const currency = useCurrency();
  const preview = usePreviewImport();
  const commit = useCommitImport();

  const [parsed, setParsed] = useState<ParsedFile | null>(null);
  const [fileName, setFileName] = useState<string | null>(null);
  const [readError, setReadError] = useState<string | null>(null);
  // One key per chosen file: a retry or a second click can never load it twice.
  const [key, setKey] = useState<string>(() => crypto.randomUUID());
  const [createMissing, setCreateMissing] = useState(true);
  const [skipInvalid, setSkipInvalid] = useState(false);
  const [balanceDate, setBalanceDate] = useState<string | null>(null);
  const [checked, setChecked] = useState<ImportPreview | null>(null);
  const [result, setResult] = useState<ImportResult | null>(null);

  const request = useMemo(
    () => (parsed ? { key, fileName, createMissingStructure: createMissing, skipInvalid, balanceDate, rows: parsed.rows } : null),
    [parsed, key, fileName, createMissing, skipInvalid, balanceDate],
  );
  const hasBalances = parsed?.rows.some((r) => r.openingBalance) ?? false;
  const missingColumns = parsed?.mapping.missing ?? [];
  const step = result ? 2 : checked ? 1 : 0;

  const reset = () => {
    setParsed(null); setFileName(null); setChecked(null); setResult(null); setReadError(null);
    setKey(crypto.randomUUID());
  };

  const onFile = async (file: File) => {
    reset();
    try {
      const data = await readSpreadsheet(file);
      setParsed(data);
      setFileName(file.name);
    } catch {
      setReadError("This file could not be read. Use an Excel (.xlsx) or CSV file.");
    }
  };

  const check = async () => {
    if (!request) return;
    setChecked(await preview.mutateAsync(request));
  };

  const load = async () => {
    if (!request) return;
    setResult(await commit.mutateAsync(request));
  };

  // A changed option means the earlier check no longer describes what would happen.
  const option = <T,>(set: (v: T) => void) => (v: T) => { set(v); setChecked(null); };

  if (result) {
    return (
      <>
        <PageHeader title="Import consumers" />
        <Card>
          <Result
            status="success" icon={<CheckCircleOutlined />}
            title={result.repeated ? "This file was already loaded" : `${result.imported.toLocaleString()} consumers loaded`}
            subTitle={result.skipped > 0 ? `${result.skipped.toLocaleString()} rows were left out because of problems.` : "Every row was loaded."}
            extra={[
              <Button key="list" type="primary" onClick={() => navigate({ to: "/consumers" })}>See the consumers</Button>,
              <Button key="again" onClick={reset}>Import another file</Button>,
            ]}
          />
          <Row gutter={[16, 16]} className="mb-4">
            <Col xs={12} md={6}><Statistic title="Meters" value={result.metersCreated} /></Col>
            <Col xs={12} md={6}><Statistic title="Opening balances" value={result.openingBalances} /></Col>
            <Col xs={12} md={6}><Statistic title="Balance total" value={formatMoney(result.openingBalanceTotal, currency)} /></Col>
            <Col xs={12} md={6}>
              <Statistic title="New places" value={result.barangaysCreated + result.zonesCreated + result.routesCreated}
                suffix={<Text type="secondary" className="text-sm">{result.barangaysCreated} barangays, {result.zonesCreated} zones, {result.routesCreated} routes</Text>} />
            </Col>
          </Row>
          <ProblemTable problems={result.problems} truncated={result.problemsTruncated} />
        </Card>
      </>
    );
  }

  return (
    <>
      <PageHeader
        title="Import consumers"
        subtitle="Load your consumers, their meters and their opening balances from a spreadsheet. Nothing is saved until you load it."
        actions={<Button icon={<DownloadOutlined />} onClick={downloadTemplate}>Download the template</Button>}
      />
      <Steps className="mb-4" current={step} items={[{ title: "Choose the file" }, { title: "Check it" }, { title: "Load it" }]} />

      <Card className="mb-4">
        <Upload.Dragger
          accept=".xlsx,.xls,.csv" maxCount={1} showUploadList={false} beforeUpload={(file) => { void onFile(file); return false; }}
        >
          <p className="ant-upload-drag-icon"><InboxOutlined /></p>
          <p className="ant-upload-text">{fileName ?? "Drop the Excel or CSV file here, or click to choose it"}</p>
          <p className="ant-upload-hint">The first sheet is read; its first line must be the column names.</p>
        </Upload.Dragger>
        {readError && <Alert className="mt-3" type="error" showIcon message={readError} />}

        {parsed && (
          <div className="mt-4">
            {parsed.rows.length === 0 ? (
              <Alert type="warning" showIcon message="The file has no rows." />
            ) : (
              <Descriptions size="small" column={1} bordered>
                <Descriptions.Item label="Rows found">{parsed.rows.length.toLocaleString()}{parsed.blankLines > 0 && <Text type="secondary"> ({parsed.blankLines} empty lines skipped)</Text>}</Descriptions.Item>
                <Descriptions.Item label="Columns used">
                  {COLUMNS.filter((c) => parsed.mapping.fields.includes(c.field)).map((c) => <Tag key={c.field}>{c.label}</Tag>)}
                </Descriptions.Item>
                {parsed.mapping.unknown.length > 0 && (
                  <Descriptions.Item label="Ignored columns">{parsed.mapping.unknown.map((u) => <Tag key={u} color="default">{u}</Tag>)}</Descriptions.Item>
                )}
              </Descriptions>
            )}
            {missingColumns.length > 0 && (
              <Alert className="mt-3" type="error" showIcon
                message={`The file has no ${missingColumns.join(", ")} column${missingColumns.length > 1 ? "s" : ""}.`}
                description="Add them, or rename the headers to match the template, then choose the file again." />
            )}
          </div>
        )}
      </Card>

      {parsed && parsed.rows.length > 0 && missingColumns.length === 0 && (
        <Card title="Options" className="mb-4">
          <div className="flex flex-col gap-3">
            <Checkbox checked={createMissing} onChange={(e) => option(setCreateMissing)(e.target.checked)}>
              Add the barangays, zones, routes and meter brands the file names, when they don't exist yet
            </Checkbox>
            <Checkbox checked={skipInvalid} onChange={(e) => option(setSkipInvalid)(e.target.checked)}>
              Load the good rows and leave out the rows with problems
            </Checkbox>
            {hasBalances && (
              <div>
                <Paragraph className="mb-1">Opening balances are as of (for rows without their own balance date)</Paragraph>
                <DatePicker
                  value={balanceDate ? dayjs(balanceDate) : null} format="MMM D, YYYY"
                  onChange={(d) => option(setBalanceDate)(d ? d.format("YYYY-MM-DD") : null)}
                />
              </div>
            )}
          </div>
          <Button type="primary" className="mt-4" loading={preview.isPending} onClick={() => void check()}>Check the file</Button>
        </Card>
      )}

      {checked && (
        <Card title="What loading would do">
          <Row gutter={[16, 16]} className="mb-4">
            <Col xs={12} md={6}><Statistic title="Rows that will load" value={checked.valid} valueStyle={{ color: "#389e0d" }} /></Col>
            <Col xs={12} md={6}><Statistic title="Rows with problems" value={checked.invalid} valueStyle={checked.invalid ? { color: "#cf1322" } : undefined} /></Col>
            <Col xs={12} md={6}><Statistic title="Meters" value={checked.meters} /></Col>
            <Col xs={12} md={6}><Statistic title="Opening balances" value={checked.openingBalances} suffix={<Text type="secondary" className="text-sm">{formatMoney(checked.openingBalanceTotal, currency)}</Text>} /></Col>
          </Row>
          {(checked.newBarangays + checked.newZones + checked.newRoutes + checked.newMeterBrands > 0) && (
            <Alert className="mb-4" type="info" showIcon
              message={`Will also add ${[
                checked.newBarangays && `${checked.newBarangays} barangay${checked.newBarangays > 1 ? "s" : ""}`,
                checked.newZones && `${checked.newZones} zone${checked.newZones > 1 ? "s" : ""}`,
                checked.newRoutes && `${checked.newRoutes} route${checked.newRoutes > 1 ? "s" : ""}`,
                checked.newMeterBrands && `${checked.newMeterBrands} meter brand${checked.newMeterBrands > 1 ? "s" : ""}`,
              ].filter(Boolean).join(", ")}.`} />
          )}
          <ProblemTable problems={checked.problems} truncated={checked.problemsTruncated} />
          <div className="mt-4 flex items-center gap-3">
            <Button type="primary" size="large" loading={commit.isPending}
              disabled={checked.valid === 0 || (checked.invalid > 0 && !skipInvalid)} onClick={() => void load()}>
              Load {checked.valid.toLocaleString()} consumers
            </Button>
            {checked.invalid > 0 && !skipInvalid && <Text type="secondary">Fix the rows above, or choose to leave them out.</Text>}
          </div>
        </Card>
      )}
    </>
  );
}

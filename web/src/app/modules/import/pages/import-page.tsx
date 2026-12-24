import { useState } from "react";
import { Alert, Card, Checkbox, Col, DatePicker, Result, Row, Statistic, Steps, Tag, Typography, Upload } from "antd";
import { DownloadOutlined, InboxOutlined } from "@ant-design/icons";
import { Link, useNavigate, useParams } from "@tanstack/react-router";
import dayjs from "dayjs";
import { Button } from "@onepunch/ui/components/button/button";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { AppTotals, PaymentLines } from "../components/payment-check";
import { ProblemRows } from "../components/problem-rows";
import { findImportKind, IMPORT_KINDS, type ImportKind } from "../constants/import-kinds";
import { useCommitImport, usePreviewImport } from "../hooks/use-import-mutations";
import type { ImportPreview, ImportResult } from "../models/import.model";
import { importApi } from "../services/import.api";
import { downloadSheet, editCell, problemSheet, readSpreadsheet, rowsWithErrors, shownColumns, type ParsedFile } from "../utils/parse-file";

const { Text } = Typography;

const rowCount = (n: number) => `${n.toLocaleString()} row${n === 1 ? "" : "s"}`;
/** Payments are posted; everything else is loaded. */
const wordsOf = (kind: ImportKind) => (kind.payments ? { done: "posted", Do: "Post", doing: "posting" } : { done: "loaded", Do: "Load", doing: "loading" });
const unchangedText = (kind: ImportKind, n: number) => `${rowCount(n)} ${kind.consumers ? "with nothing to add, skipped" : "already here, left unchanged"}`;

/** The one import screen: get the template, choose the file, check it, fix it, load it. */
export default function ImportPage() {
  const { kind } = useParams({ strict: false }) as { kind?: string };
  const found = findImportKind(kind);
  // The route only lets known kinds in. The key starts each kind afresh.
  return found ? <ImportScreen key={found.id} kind={found} /> : null;
}

function ImportScreen({ kind }: { kind: ImportKind }) {
  const navigate = useNavigate();
  const currency = useCurrency();
  const preview = usePreviewImport(kind);
  const commit = useCommitImport(kind);
  const words = wordsOf(kind);

  const [parsed, setParsed] = useState<ParsedFile | null>(null);
  const [fileName, setFileName] = useState<string | null>(null);
  const [readError, setReadError] = useState<string | null>(null);
  // One key per chosen file: a retry or a second click can never load it twice.
  const [key, setKey] = useState<string>(() => crypto.randomUUID());
  const [createMissing, setCreateMissing] = useState(true);
  const [balanceDate, setBalanceDate] = useState<string | null>(null);
  const [checked, setChecked] = useState<ImportPreview | null>(null);
  /** Something changed since the check: it no longer describes what a load would do. */
  const [stale, setStale] = useState(false);
  const [result, setResult] = useState<ImportResult | null>(null);

  const rows = parsed?.rows ?? [];
  const missing = parsed?.mapping.missing ?? [];
  const columns = parsed ? shownColumns(kind.columns, parsed.mapping) : [];
  const hasBalances = rows.some((r) => r.cells.openingBalance);
  const request = (skipInvalid: boolean) => ({ key, fileName, skipInvalid, rows, createMissingStructure: createMissing, balanceDate });

  const start = (file: ParsedFile | null, name: string | null) => {
    setParsed(file); setFileName(name); setChecked(null); setStale(false); setResult(null); setReadError(null);
    setKey(crypto.randomUUID());
  };

  const onFile = async (file: File) => {
    start(null, null);
    try {
      start(await readSpreadsheet(file, kind.columns), file.name);
    } catch {
      setReadError("This file could not be read. Use an Excel (.xlsx) or CSV file.");
    }
  };

  const check = async () => {
    setChecked(await preview.mutateAsync(request(false)));
    setStale(false);
  };

  const downloadProblems = (from: ImportPreview | ImportResult) =>
    downloadSheet(problemSheet(rows, from.problems, columns), `${kind.id}-problem-rows.xlsx`);

  const template = () => void openFile(importApi.templateUrl(kind), { download: `water-works-${kind.id}-template.xlsx` });
  const header = (
    <PageHeader
      title={kind.payments ? kind.title : `Import: ${kind.title}`} subtitle={kind.subtitle}
      actions={<Button onClick={() => void navigate({ to: kind.list.path as never })}>Back to {kind.list.label}</Button>}
    />
  );

  if (result) {
    const next = kind.next && IMPORT_KINDS[kind.next];
    const places = (result.barangaysCreated ?? 0) + (result.zonesCreated ?? 0) + (result.routesCreated ?? 0);
    return (
      <>
        {header}
        <Card>
          <Result
            status="success"
            title={result.repeated ? `This file was already ${words.done}` : `${kind.payments ? `${result.imported.toLocaleString()} payment${result.imported === 1 ? "" : "s"}` : rowCount(result.imported)} ${words.done}`}
            subTitle={[
              result.firstNumber && (result.firstNumber === result.lastNumber ? result.firstNumber : `${result.firstNumber} to ${result.lastNumber}`),
              result.paymentTotal !== undefined && formatMoney(result.paymentTotal, currency),
              result.skipped > 0 && `${rowCount(result.skipped)} left out because of problems`,
              result.unchanged > 0 && unchangedText(kind, result.unchanged),
            ].filter(Boolean).join(" · ")}
            extra={[
              next && <Button key="next" type="primary" onClick={() => void navigate({ to: `/import/${next.id}` as never })}>Next: {next.title}</Button>,
              <Button key="list" type={next ? "default" : "primary"} onClick={() => void navigate({ to: kind.list.path as never })}>See {kind.list.label}</Button>,
              <Button key="again" onClick={() => start(null, null)}>{kind.payments ? "Upload" : "Import"} another file</Button>,
            ]}
          />
          {kind.consumers && (
            <Row gutter={[16, 16]} className="mb-4">
              <Col xs={12} md={6}><Statistic title="Meters" value={result.metersCreated} /></Col>
              <Col xs={12} md={6}><Statistic title="Opening balances" value={result.openingBalances} /></Col>
              <Col xs={12} md={6}><Statistic title="Balance total" value={formatMoney(result.openingBalanceTotal ?? 0, currency)} /></Col>
              <Col xs={12} md={6}><Statistic title="New places" value={places} /></Col>
            </Row>
          )}
          {result.byApp && result.byApp.length > 1 && <AppTotals apps={result.byApp} currency={currency} />}
          {result.skipped > 0 && !result.repeated && (
            <>
              <div className="mb-3 flex flex-wrap items-center gap-2">
                <Text strong>The rows left out</Text>
                <Button size="small" onClick={() => start({ ...parsed!, rows: rowsWithErrors(rows, result.problems) }, fileName)}>Fix them here</Button>
                <Button size="small" icon={<DownloadOutlined />} onClick={() => downloadProblems(result)}>Download them</Button>
              </div>
              <ProblemRows problems={result.problems.filter((p) => p.errors.length > 0)} rows={rows} columns={columns} />
            </>
          )}
        </Card>
      </>
    );
  }

  const ready = rows.length > 0 && missing.length === 0;
  const added = checked && [
    [checked.newBarangays, "barangay"], [checked.newZones, "zone"], [checked.newRoutes, "route"], [checked.newMeterBrands, "meter brand"],
  ].filter(([n]) => n).map(([n, what]) => `${n} ${what}${n === 1 ? "" : "s"}`).join(", ");

  return (
    <>
      {header}
      <Steps className="mb-4!" current={checked ? 2 : ready ? 1 : 0} items={[{ title: "Fill in the template" }, { title: "Check the file" }, { title: `Fix and ${words.Do.toLowerCase()}` }]} />

      <Card className="mb-4">
        <div className="mb-4 flex flex-wrap items-center gap-3">
          <Button icon={<DownloadOutlined />} onClick={template}>Download the template</Button>
          <Text type="secondary">Your own setup is in its dropdowns. Fill it in, save it, then choose it below. Nothing is saved until you {words.Do.toLowerCase()} it.</Text>
        </div>
        <Upload.Dragger accept=".xlsx,.xls,.csv" maxCount={1} showUploadList={false} beforeUpload={(file) => { void onFile(file); return false; }}>
          <p className="ant-upload-drag-icon"><InboxOutlined /></p>
          <p className="ant-upload-text">{fileName ?? "Drop the Excel or CSV file here, or click to choose it"}</p>
          <p className="ant-upload-hint">The first sheet is read; its first line must be the column names.</p>
        </Upload.Dragger>
        {readError && <Alert className="mt-3!" type="error" showIcon message={readError} />}
        {parsed && missing.length > 0 && (
          <Alert className="mt-3!" type="error" showIcon message={`The file has no ${missing.join(", ")} column${missing.length > 1 ? "s" : ""}.`}
            description="Add them, or rename the headers to match the template, then choose the file again." />
        )}
        {parsed && missing.length === 0 && rows.length === 0 && <Alert className="mt-3!" type="warning" showIcon message="The file has no rows." />}

        {ready && (
          <div className="mt-4 flex flex-col gap-3">
            <Text>
              {rowCount(rows.length)} found.
              {parsed!.mapping.unknown.length > 0 && <> Columns not used: {parsed!.mapping.unknown.map((u) => <Tag key={u}>{u}</Tag>)}</>}
            </Text>
            {kind.consumers && kind.id !== "consumer-balances" && (
              <Checkbox checked={createMissing} onChange={(e) => { setCreateMissing(e.target.checked); setStale(true); }}>
                {kind.id === "consumers"
                  ? "Add the barangays, zones, routes and meter brands the file names, when they don't exist yet"
                  : "Add the meter brands the file names, when they don't exist yet"}
              </Checkbox>
            )}
            {hasBalances && (
              <div className="flex flex-wrap items-center gap-2">
                <Text>Balances are as of</Text>
                <DatePicker value={balanceDate ? dayjs(balanceDate) : null} format="MMM D, YYYY"
                  onChange={(d) => { setBalanceDate(d ? d.format("YYYY-MM-DD") : null); setStale(true); }} />
                <Text type="secondary">for rows without their own balance date</Text>
              </div>
            )}
            {!checked && <div><Button type="primary" loading={preview.isPending} onClick={() => void check()}>Check the file</Button></div>}
          </div>
        )}
      </Card>

      {ready && checked && (
        <Card title={`What ${words.doing} would do`}>
          <Row gutter={[16, 16]} className="mb-4">
            <Col xs={12} md={6}><Statistic title={`Rows that will ${words.Do.toLowerCase()}`} value={checked.valid} /></Col>
            <Col xs={12} md={6}><Statistic title="Rows with problems" value={checked.invalid} /></Col>
            {checked.paymentTotal !== undefined && <Col xs={12} md={6}><Statistic title="Total amount" value={formatMoney(checked.paymentTotal, currency)} /></Col>}
            {kind.consumers && kind.id !== "consumer-balances" && <Col xs={12} md={6}><Statistic title="Meters" value={checked.meters} /></Col>}
            {hasBalances && kind.id !== "consumer-meters" && (
              <Col xs={12} md={6}>
                <Statistic title="Opening balances" value={checked.openingBalances} suffix={<Text type="secondary" className="text-sm">{formatMoney(checked.openingBalanceTotal ?? 0, currency)}</Text>} />
              </Col>
            )}
          </Row>
          {checked.byApp && checked.byApp.length > 0 && <AppTotals apps={checked.byApp} currency={currency} />}
          {checked.unchanged > 0 && <Alert className="mb-3!" type="info" showIcon message={`${unchangedText(kind, checked.unchanged)}.`} />}
          {added && <Alert className="mb-3!" type="info" showIcon message={`Will also add ${added}.`} />}
          {checked.invalid > 0 && (
            <div className="mb-3 flex flex-wrap items-center gap-3">
              <Text>Correct the rows here and check again, or fix them in Excel and choose that file.</Text>
              <Button size="small" icon={<DownloadOutlined />} onClick={() => downloadProblems(checked)}>Download problem rows</Button>
            </div>
          )}
          <ProblemRows problems={checked.problems} rows={rows} columns={columns}
            onEdit={(row, field, text) => { setParsed((p) => p && { ...p, rows: editCell(p.rows, row, field, text) }); setStale(true); }} />
          {checked.payments && checked.payments.length > 0 && !stale && <PaymentLines payments={checked.payments} currency={currency} />}

          <div className="mt-4 flex flex-wrap items-center gap-3">
            {(stale || checked.invalid > 0) && (
              <Button type={stale ? "primary" : "default"} loading={preview.isPending} onClick={() => void check()}>Check again</Button>
            )}
            <Button type={stale || checked.invalid > 0 ? "default" : "primary"} loading={commit.isPending} disabled={stale || preview.isPending || checked.valid === 0}
              onClick={() => void commit.mutateAsync(request(checked.invalid > 0)).then(setResult)}>
              {checked.invalid > 0 ? `${words.Do} only the ${rowCount(checked.valid)} without problems` : `${words.Do} ${rowCount(checked.valid)}`}
            </Button>
            {stale && <Text type="secondary">Something changed. Check again before {words.doing}.</Text>}
            {!stale && checked.valid === 0 && checked.invalid === 0 && <Text type="secondary">There is nothing new to {words.Do.toLowerCase()}. <Link to={kind.list.path as never}>See {kind.list.label}</Link></Text>}
          </div>
        </Card>
      )}
    </>
  );
}

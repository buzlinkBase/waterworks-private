import { useState } from "react";
import { Alert, Card, Checkbox, Col, Input, Popconfirm, Row, Select, Spin, Statistic, Tabs, Tag, notification } from "antd";
import { ArrowRightOutlined, CalendarOutlined, DeleteOutlined, FileExcelOutlined, PrinterOutlined, ReloadOutlined } from "@ant-design/icons";
import { useNavigate, useParams } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PageHeader } from "@/shared/components/page-header";
import { useCurrency } from "@/shared/hooks/use-currency";
import { formatMoney, formatReading } from "@/shared/utils/format";
import { openFile } from "@/shared/utils/open-file";
import { BillDrawer } from "../components/bill-drawer";
import { RemoveBillModal, type RemovableBill } from "../components/remove-bill-modal";
import { RemoveRunModal } from "../components/remove-run-modal";
import { EXCEPTION_LABEL, SCOPE_LABEL, STATUS_COLOR, WARNING_COLOR } from "../constants/label.const";
import { useGenerate, usePost, useRelease, useRun, useRunBills, useRunExceptions } from "../hooks/use-billing-queries";
import type { BillException, BillListItem, BillQuery, BillState } from "../models/billing.model";
import { billingApi } from "../services/billing.api";
import { FitTable } from "@onepunch/ui/components/fit-table/fit-table";

export default function BillRun() {
  const { id } = useParams({ strict: false }) as { id: string };
  const navigate = useNavigate();
  const currency = useCurrency();
  const { data: run, isLoading, isError } = useRun(id);
  const [query, setQuery] = useState<BillQuery>({ page: 1, pageSize: 25 });
  const { data: bills, isLoading: loadingBills, isFetching } = useRunBills(id, query);
  const { data: exceptions } = useRunExceptions(id);
  const generate = useGenerate();
  const post = usePost();
  const release = useRelease();
  const [removing, setRemoving] = useState(false);
  const [removingBill, setRemovingBill] = useState<RemovableBill | null>(null);
  const [openBill, setOpenBill] = useState<string | null>(null);

  if (isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  if (isError || !run) return <Alert type="error" showIcon message="This bill run could not be loaded." />;

  const change = (patch: Partial<BillQuery>) => setQuery((q) => ({ ...q, ...patch, page: 1 }));
  const bills_ = run.drafts + run.posted + run.released;

  return (
    <>
      <PageHeader
        title={`${run.periodName} · ${run.scope === "Location" ? SCOPE_LABEL.Location : run.scopeName}`}
        subtitle={<><Tag color={STATUS_COLOR[run.status]}>{run.status}</Tag> {SCOPE_LABEL[run.scope]} run, made {new Date(run.generatedAt).toLocaleString()}</>}
        actions={
          <>
            <PermissionGate permission="waterworks:Bill Run:Run">
              <Button icon={<ReloadOutlined />} loading={generate.isPending}
                onClick={async () => {
                  const r = await generate.mutateAsync({ billingPeriodId: run.periodId, scope: run.scope, scopeId: run.scopeId });
                  if (r.drafts > 0 || r.posted + r.released === 0) notification.success({ message: "The bills were made again." });
                  else notification.info({ message: "Nothing to make again", description: "Every bill here is already posted, so none changed. To bill this again from the start, use Remove run first." });
                }}>
                Make again
              </Button>
            </PermissionGate>
            <PermissionGate permission="waterworks:Bill:Print">
              <Button icon={<PrinterOutlined />} disabled={bills_ === 0} onClick={() => void openFile(billingApi.url(`runs/${run.id}/bills/pdf`))}>Print SOAs</Button>
            </PermissionGate>
            <PermissionGate permission="waterworks:Bill Run:Export">
              <Button icon={<FileExcelOutlined />} onClick={() => void openFile(billingApi.url(`runs/${run.id}/proof/xlsx`), { download: `proof-list-${run.periodName.replace(" ", "-")}.xlsx` })}>Proof list (Excel)</Button>
            </PermissionGate>
            <PermissionGate permission="waterworks:Bill Run:Post">
              <Popconfirm
                title={`Post ${run.drafts} bill${run.drafts === 1 ? "" : "s"}?`}
                description={`This numbers them and adds ${formatMoney(run.totalCharges, currency)} to the consumers' ledgers. It can't be undone.${run.exceptions > 0 ? ` ${run.exceptions} consumer${run.exceptions === 1 ? "" : "s"} will not be billed. The Not billed tab says why.` : ""}`}
                okText="Post the bills" onConfirm={async () => { const r = await post.mutateAsync(run.id); notification.success({ message: `${r.posted} bills posted.` }); }}
              >
                <Button type="primary" disabled={run.drafts === 0} loading={post.isPending}>Post bills</Button>
              </Popconfirm>
            </PermissionGate>
            <PermissionGate permission="waterworks:Bill Run:Release">
              <Popconfirm title={`Release ${run.posted} posted bill${run.posted === 1 ? "" : "s"}?`} description="They are then handed out. A released bill is final." okText="Release"
                onConfirm={async () => { const r = await release.mutateAsync(run.id); notification.success({ message: `${r.released} bills released.` }); }}>
                <Button disabled={run.posted === 0} loading={release.isPending}>Release</Button>
              </Popconfirm>
            </PermissionGate>
            <PermissionGate permission="waterworks:Bill Run:Post">
              <Button danger icon={<DeleteOutlined />} onClick={() => setRemoving(true)}>Remove run</Button>
            </PermissionGate>
          </>
        }
      />
      <RemoveRunModal run={run} open={removing} onClose={() => setRemoving(false)} />

      {run.drafts > 0 && (
        <Alert className="mb-4" type="info" showIcon
          message="This is the proof list: nothing is final yet."
          description="Check the bills and the consumers who could not be billed. If a reading, a rate or a payment changes, make the bills again. Post when it is right." />
      )}

      <Row gutter={[16, 16]} className="mb-4">
        <Col xs={12} md={6}><Card><Statistic title="Bills" value={bills_} /></Card></Col>
        <Col xs={12} md={6}><Card><Statistic title="Water charges" value={formatMoney(run.totalCharges, currency)} /></Card></Col>
        <Col xs={12} md={6}><Card><Statistic title="Total due" value={formatMoney(run.totalDue, currency)} /></Card></Col>
        <Col xs={12} md={6}><Card><Statistic title="Not billed" value={run.exceptions} valueStyle={run.exceptions ? { color: "#cf1322" } : undefined} /></Card></Col>
      </Row>

      <Card>
        <Tabs
          items={[
            {
              key: "bills", label: `Bills (${bills_})`,
              children: (
                <>
                  <div className="mb-4 flex flex-wrap items-center gap-2">
                    <Input.Search allowClear className="w-72" placeholder="Name, account or bill number" onSearch={(v) => change({ search: v || undefined })} />
                    <Select allowClear placeholder="Status" className="w-36" value={query.state} onChange={(v: BillState | undefined) => change({ state: v })}
                      options={(["Draft", "Posted", "Released"] as const).map((s) => ({ value: s, label: s }))} />
                    <Checkbox checked={query.warningsOnly} onChange={(e) => change({ warningsOnly: e.target.checked })}>With a warning</Checkbox>
                  </div>
                  <FitTable<BillListItem>
                    rowKey="id" size="middle" loading={loadingBills || isFetching} dataSource={bills?.items ?? []}
                    locale={{ emptyText: "No bills. Approve readings, then make the bills again." }}
                    onRow={(b) => ({ onClick: () => setOpenBill(b.id), className: "cursor-pointer" })}
                    pagination={{
                      current: bills?.page ?? 1, pageSize: bills?.pageSize ?? 25, total: bills?.total ?? 0, showSizeChanger: false,
                      showTotal: (t) => `${t.toLocaleString()} bills`, onChange: (page) => setQuery((q) => ({ ...q, page })),
                    }}
                    columns={[
                      { title: "Bill no.", dataIndex: "billNumber", width: 120, render: (v: string | null) => v ?? "—" },
                      { title: "Account", dataIndex: "accountNo", width: 110 },
                      { title: "Consumer", dataIndex: "consumerName" },
                      { title: "Route", key: "route", render: (_, b) => `${b.zoneName} · ${b.routeName}` },
                      { title: "Reading", key: "reading", align: "right", render: (_, b) => `${formatReading(b.previousReading)} → ${formatReading(b.currentReading)}` },
                      { title: "Use (m³)", dataIndex: "consumption", align: "right", render: (v: number) => formatReading(v) },
                      { title: "Charges", dataIndex: "currentCharges", align: "right", render: (v: number) => formatMoney(v, currency) },
                      { title: "Previous", dataIndex: "previousBalance", align: "right", render: (v: number) => (v === 0 ? "—" : formatMoney(v, currency)) },
                      { title: "Total due", dataIndex: "totalDue", align: "right", render: (v: number) => <strong>{formatMoney(v, currency)}</strong> },
                      { title: "Advance left", dataIndex: "advanceLeft", align: "right", render: (v: number) => (v > 0 ? formatMoney(v, currency) : "—") },
                      { title: "Check", dataIndex: "warnings", render: (w: string[]) => w.map((x) => <Tag key={x} color={WARNING_COLOR[x]}>{x}</Tag>) },
                      { title: "Status", dataIndex: "state", width: 100, render: (v: BillState) => <Tag color={v === "Draft" ? "blue" : v === "Posted" ? "green" : "default"}>{v}</Tag> },
                      {
                        title: "", key: "actions", width: 96,
                        // The row opens the bill, so a click here must not reach it.
                        render: (_, b) => (
                          <span className="flex justify-end gap-1" onClick={(e) => e.stopPropagation()}>
                            <PermissionGate permission="waterworks:Bill:Print">
                              <IconAction title="Print SOA" icon={<PrinterOutlined />} onClick={() => void openFile(billingApi.url(`bills/${b.id}/pdf`))} />
                            </PermissionGate>
                            <PermissionGate permission="waterworks:Bill Run:Post">
                              <IconAction title="Remove bill" danger icon={<DeleteOutlined />} onClick={() => setRemovingBill(b)} />
                            </PermissionGate>
                          </span>
                        ),
                      },
                    ]}
                  />
                </>
              ),
            },
            {
              key: "exceptions", label: `Not billed (${exceptions?.length ?? 0})`,
              children: (
                <>
                  <Alert className="mb-4" type={exceptions?.length ? "warning" : "success"} showIcon
                    message={exceptions?.length ? "These consumers were left out of the bills. Fix the cause, then make the bills again." : "Everyone in this run could be billed."} />
                  <FitTable<BillException>
                    rowKey="consumerId" size="middle" dataSource={exceptions ?? []} pagination={{ pageSize: 25, hideOnSinglePage: true }}
                    columns={[
                      { title: "Account", dataIndex: "accountNo", width: 110 },
                      { title: "Consumer", dataIndex: "consumerName" },
                      { title: "Route", dataIndex: "routeName" },
                      { title: "Problem", dataIndex: "kind", render: (v: string, e) => <><Tag color={e.billedWith ? "default" : "red"}>{EXCEPTION_LABEL[v] ?? v}</Tag>{e.billedWith && <Tag color="green">Billed with {e.billedWith}</Tag>}</> },
                      { title: "Details", dataIndex: "message" },
                      {
                        title: "", key: "fix", width: 56,
                        render: (_, e) => e.kind === "NoMeter" ? <IconAction title="Open consumer" icon={<ArrowRightOutlined />} onClick={() => void navigate({ to: "/consumers/$id", params: { id: e.consumerId } })} />
                          : e.kind === "NoSchedule" ? <IconAction title="Set the schedule" icon={<CalendarOutlined />} onClick={() => void navigate({ to: "/periods/$id", params: { id: run.periodId } })} />
                          : e.kind === "NoRate" ? <IconAction title="Open rates" icon={<ArrowRightOutlined />} onClick={() => void navigate({ to: "/rates" })} />
                          : <IconAction title="Open readings" icon={<ArrowRightOutlined />} onClick={() => void navigate({ to: "/readings/review" })} />,
                      },
                    ]}
                  />
                </>
              ),
            },
          ]}
        />
      </Card>
      <BillDrawer billId={openBill} onClose={() => setOpenBill(null)} onRemove={(b) => { setOpenBill(null); setRemovingBill(b); }} />
      {removingBill && <RemoveBillModal key={removingBill.id} bill={removingBill} onClose={() => setRemovingBill(null)} />}
    </>
  );
}

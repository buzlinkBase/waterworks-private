import { lazy, memo, Suspense, useCallback, useMemo, useRef, useState, type DragEvent } from "react";
import { Alert, Card, Empty, InputNumber, Modal, Spin, Tag, Typography, message } from "antd";
import { ArrowDownOutlined, ArrowUpOutlined, HolderOutlined, SaveOutlined, SwapOutlined, UndoOutlined } from "@ant-design/icons";
import { Link, useBlocker, useParams } from "@tanstack/react-router";
import { Button } from "@onepunch/ui/components/button/button";
import { IconAction } from "@onepunch/ui/components/icon-action/icon-action";
import { PermissionGate } from "@onepunch/ui/components/permission-gate/permission-gate";
import { PageHeader } from "@/shared/components/page-header";
import { RouteSwitcher } from "../components/route-switcher";
import { useArrangeRoute, useRouteWalk } from "../hooks/use-structure-queries";
import type { RouteStop } from "../models/structure.model";
import { moveItem } from "../utils/move-item";
import { placedStops } from "../utils/placed-stops";

// It brings the map library: loaded only when someone on the route has a location.
const RouteMap = lazy(() => import("../components/route-map"));

export default function ArrangeRoute() {
  const { id } = useParams({ strict: false }) as { id: string };
  return (
    <>
      <PermissionGate permission="waterworks:Structure:View"><RouteSwitcher routeId={id} /></PermissionGate>
      {/* A route starts clean: an order never saved must not follow to the next one. */}
      <RouteOrder key={id} id={id} />
    </>
  );
}

/** Puts the consumers of a route in the order the reader walks them. Nothing is saved until Save is pressed. */
function RouteOrder({ id }: { id: string }) {
  const { data: walk, isLoading, isError, refetch } = useRouteWalk(id);
  const arrange = useArrangeRoute(id);
  /** The new order, as consumer ids. Null until something is moved. */
  const [order, setOrder] = useState<string[] | null>(null);
  const dragged = useRef<number | null>(null);
  const [over, setOver] = useState<number | null>(null);
  const [selectedId, setSelectedId] = useState<string | null>(null);

  const saved = useMemo(() => (walk?.stops ?? []).map((s) => s.id), [walk]);
  const byId = useMemo(() => new Map((walk?.stops ?? []).map((s) => [s.id, s])), [walk]);
  const ids = order ?? saved;
  const placed = useMemo(() => placedStops(ids, byId), [ids, byId]);
  const changed = order !== null && (order.length !== saved.length || order.some((x, i) => x !== saved[i]));
  const uneven = (walk?.stops ?? []).some((s, i) => s.sequence !== (i + 1) * 10);

  useBlocker({
    disabled: !changed,
    enableBeforeUnload: () => changed,
    shouldBlockFn: () => new Promise<boolean>((resolve) => {
      Modal.confirm({
        title: "Leave without saving the new order?",
        content: "The consumers you moved go back to where they were.",
        okText: "Leave", okButtonProps: { danger: true }, cancelText: "Keep arranging",
        onOk: () => resolve(false), onCancel: () => resolve(true),
      });
    }),
  });

  const move = useCallback((from: number, to: number) => setOrder((o) => moveItem(o ?? saved, from, to)), [saved]);
  const grab = useCallback((index: number, e: DragEvent<HTMLElement>) => {
    dragged.current = index;
    e.dataTransfer.effectAllowed = "move";
    e.dataTransfer.setData("text/plain", String(index)); // Firefox starts no drag without data
    const row = e.currentTarget.closest("li");
    if (row) e.dataTransfer.setDragImage(row, 16, 16);
  }, []);
  const hover = useCallback((index: number) => { if (dragged.current !== null) setOver(index); }, []);
  const release = useCallback(() => { dragged.current = null; setOver(null); }, []);
  const drop = useCallback((index: number) => {
    if (dragged.current !== null && dragged.current !== index) move(dragged.current, index);
    release();
  }, [move, release]);

  const findInList = useCallback((consumerId: string) => {
    setSelectedId(consumerId);
    document.getElementById(`stop-${consumerId}`)?.scrollIntoView({ behavior: "smooth", block: "nearest" });
  }, []);

  if (isLoading) return <div className="flex h-64 items-center justify-center"><Spin /></div>;
  if (isError || !walk) return <Alert type="error" showIcon message="This route could not be loaded." />;

  const save = async () => {
    await arrange.mutateAsync(ids);
    setOrder(null);
    void message.success("The walking order is saved.");
  };

  return (
    <>
      <PageHeader
        title={`Arrange ${walk.name}`}
        subtitle={`${walk.zoneName} · ${walk.barangayName}. Put the consumers in the order the reader walks them: drag a row, use the arrows, or type its place.`}
        actions={
          <>
            <Button icon={<UndoOutlined />} disabled={order === null || arrange.isPending} onClick={() => { setOrder(null); void refetch(); }}>Undo changes</Button>
            <Button icon={<SwapOutlined rotate={90} />} disabled={ids.length < 2 || arrange.isPending} onClick={() => setOrder([...ids].reverse())}>Reverse direction</Button>
            <Button type="primary" icon={<SaveOutlined />} loading={arrange.isPending} disabled={!changed && !uneven} onClick={() => void save().catch(() => undefined)}>Save order</Button>
          </>
        }
      />
      <div className={placed.length > 0 ? "grid items-start gap-4 lg:grid-cols-2" : undefined}>
        <Card size="small">
          {ids.length === 0 ? <Empty description="No consumers on this route yet." /> : (
            <ol className="m-0 list-none p-0">
              {ids.map((x, i) => {
                const stop = byId.get(x);
                return stop && (
                  <Row key={x} stop={stop} index={i} last={i === ids.length - 1} over={over === i} selected={x === selectedId} onSelect={stop.latitude != null && stop.longitude != null ? setSelectedId : undefined} disabled={arrange.isPending}
                    onMove={move} onGrab={grab} onHover={hover} onDrop={drop} onRelease={release} />
                );
              })}
            </ol>
          )}
        </Card>
        {placed.length > 0 && (
          <div className="order-first lg:sticky lg:top-20 lg:order-none">
            <Suspense fallback={<div className="flex h-72 items-center justify-center"><Spin /></div>}><RouteMap stops={placed} selectedId={selectedId} onSelect={findInList} /></Suspense>
          </div>
        )}
      </div>
      <Typography.Paragraph type="secondary" className="mt-3">
        Saving numbers them 10, 20, 30 and so on, so a new connection can be put between two neighbors. Closed accounts are not shown.
        {placed.length < ids.length && <> {(ids.length - placed.length).toLocaleString()} of {ids.length.toLocaleString()} here {ids.length - placed.length === 1 ? "has" : "have"} no location, so the map leaves them out. <Link to="/map">Add locations</Link></>}
      </Typography.Paragraph>
    </>
  );
}

interface RowProps {
  stop: RouteStop;
  index: number;
  last: boolean;
  over: boolean;
  selected: boolean;
  /** Left out when it has no location to show. */
  onSelect?: (id: string) => void;
  disabled: boolean;
  onMove: (from: number, to: number) => void;
  onGrab: (index: number, e: DragEvent<HTMLElement>) => void;
  onHover: (index: number) => void;
  onDrop: (index: number) => void;
  onRelease: () => void;
}

/** Memoized: a route can have hundreds of rows, and a move changes only the ones it passes. */
const Row = memo(function Row({ stop, index, last, over, selected, onSelect, disabled, onMove, onGrab, onHover, onDrop, onRelease }: RowProps) {
  const [place, setPlace] = useState<number | null>(null);
  const go = () => {
    if (place !== null && place !== index + 1) onMove(index, place - 1);
    setPlace(null);
  };
  return (
    <li id={`stop-${stop.id}`}
      className={`flex scroll-mt-20 items-center gap-2 border-0 border-b border-solid border-black/10 px-1 py-2 last:border-b-0 dark:border-white/10 ${over ? "bg-(--primary)/10" : selected ? "bg-gray-500/10" : ""}`}
      onDragOver={(e) => { e.preventDefault(); onHover(index); }}
      onDrop={(e) => { e.preventDefault(); onDrop(index); }}
    >
      <span draggable={!disabled} title="Drag to move" className="hidden cursor-grab px-1 sm:inline" onDragStart={(e) => onGrab(index, e)} onDragEnd={onRelease}>
        <HolderOutlined />
      </span>
      <InputNumber
        className="w-16!" size="small" min={1} precision={0} controls={false} keyboard={false} disabled={disabled} aria-label={`Place of ${stop.name}`}
        value={place ?? index + 1} onChange={setPlace} onPressEnter={go} onBlur={go}
      />
      <div className="min-w-0 flex-1">
        <div className="truncate">
          {onSelect ? <button type="button" title="Show on the map" aria-pressed={selected} className="cursor-pointer border-0 bg-transparent p-0 text-left text-inherit hover:underline" onClick={() => onSelect(stop.id)}>{stop.name}</button> : stop.name}{" "}
          {stop.state !== "Active" && <Tag>{stop.state}</Tag>}
        </div>
        <Typography.Text type="secondary" className="block truncate text-xs">
          {[stop.accountNo, stop.meterNo && `Meter ${stop.meterNo}`, stop.address].filter(Boolean).join(" · ")}
        </Typography.Text>
      </div>
      <IconAction title="Move up" icon={<ArrowUpOutlined />} disabled={disabled || index === 0} onClick={() => onMove(index, index - 1)} />
      <IconAction title="Move down" icon={<ArrowDownOutlined />} disabled={disabled || last} onClick={() => onMove(index, index + 1)} />
    </li>
  );
});

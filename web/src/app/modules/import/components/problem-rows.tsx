import { Input, Table, Typography } from "antd";
import type { ImportColumn } from "../constants/import-kinds";
import type { ImportRow, ImportRowProblem } from "../models/import.model";

const { Text } = Typography;

interface Props {
  problems: ImportRowProblem[];
  rows: ImportRow[];
  columns: ImportColumn[];
  /** Absent once the file is loaded: the rows can only be read. */
  onEdit?: (row: number, field: string, text: string) => void;
}

/** The rows with something to fix, the reason first, each cell open for correction. */
export function ProblemRows({ problems, rows, columns, onEdit }: Props) {
  if (problems.length === 0) return null;
  const byLine = new Map(rows.map((r) => [r.row, r]));
  return (
    <Table<ImportRowProblem>
      rowKey="row" size="small" dataSource={problems} scroll={{ x: "max-content" }}
      pagination={{ pageSize: 10, hideOnSinglePage: true, showSizeChanger: false, showTotal: (n) => `${n.toLocaleString()} rows` }}
      columns={[
        { title: "Line", dataIndex: "row", width: 70, fixed: "left" },
        {
          title: "What to fix", key: "why", width: 280, fixed: "left",
          render: (_, p) => (
            <div className="flex w-64 flex-col gap-1 whitespace-normal">
              {p.errors.map((e) => <Text key={e} type="danger">{e}</Text>)}
              {p.warnings.map((w) => <Text key={w} type="warning">{w}</Text>)}
            </div>
          ),
        },
        ...columns.map((c) => ({
          title: c.label, key: c.field, width: 160,
          render: (_: unknown, p: ImportRowProblem) => {
            const value = byLine.get(p.row)?.cells[c.field] ?? "";
            if (!onEdit) return value || "—";
            return (
              <Input key={value} className="w-36" size="small" defaultValue={value} aria-label={`${c.label}, line ${p.row}`}
                onPressEnter={(e) => e.currentTarget.blur()}
                onBlur={(e) => { if (e.target.value !== value) onEdit(p.row, c.field, e.target.value); }} />
            );
          },
        })),
      ]}
    />
  );
}

import type { Key, ReactNode } from "react";
import "./FocusWorkspace.css";

export type ResourceColumn<T> = {
  key: string;
  label: string;
  cell: (row: T) => ReactNode;
  rowHeader?: boolean;
};

export function ResourceTable<T>({ caption, rows, columns, rowKey }: {
  caption: string;
  rows: readonly T[];
  columns: readonly ResourceColumn<T>[];
  rowKey: (row: T) => Key;
}) {
  return (
    <div className="f-resource-scroll" tabIndex={0} role="region" aria-label={caption}>
      <table className="f-resource-table">
        <caption className="sr-only">{caption}</caption>
        <thead>
          <tr>{columns.map((column) => <th key={column.key} scope="col">{column.label}</th>)}</tr>
        </thead>
        <tbody>
          {rows.map((row) => (
            <tr key={rowKey(row)}>
              {columns.map((column) => column.rowHeader
                ? <th key={column.key} scope="row">{column.cell(row)}</th>
                : <td key={column.key}>{column.cell(row)}</td>)}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

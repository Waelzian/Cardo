import { useEffect, useRef, type Key, type ReactNode, type UIEventHandler } from "react";
import "./FocusWorkspace.css";

export type ResourceColumn<T> = {
  key: string;
  label: string;
  cell: (row: T) => ReactNode;
  rowHeader?: boolean;
};

export type ResourceTableProps<T> = {
  caption: string;
  rows: readonly T[];
  columns: readonly ResourceColumn<T>[];
  rowKey: (row: T) => Key;
  /**
   * 信号灯：只挑“对用户有意义”的字段组成签名；轮询后签名变化的行高亮一次。
   * 不传则不高亮——心跳时间这类每次刷新都变的字段不应该让整行闪。
   */
  rowSignature?: (row: T) => string;
};

type SeenRow = { signature: string; flip: boolean };

export function ResourceTable<T>({
  caption,
  rows,
  columns,
  rowKey,
  rowSignature,
}: ResourceTableProps<T>) {
  // 两个等价的闪烁类轮流使用：类名切换才能让 CSS 动画重新播放。
  const seen = useRef(new Map<Key, SeenRow>());
  const entries = rows.map((row) => {
    const key = rowKey(row);
    const signature = rowSignature?.(row) ?? null;
    const previous = signature === null ? undefined : seen.current.get(key);
    const changed = previous !== undefined && previous.signature !== signature;

    return { key, signature, changed, flip: changed ? !previous.flip : false };
  });

  // 提交之后才更新签名，保证重复渲染（StrictMode）读到同一份“上一次的内容”。
  useEffect(() => {
    const next = new Map<Key, SeenRow>();

    for (const entry of entries) {
      if (entry.signature !== null) {
        next.set(entry.key, {
          signature: entry.signature,
          flip: entry.changed ? entry.flip : seen.current.get(entry.key)?.flip ?? false,
        });
      }
    }

    seen.current = next;
  });

  // 表头吸顶后，内容从它下面滚过时给表头加一道投影；直接写 DOM，不触发重渲染。
  const onScroll: UIEventHandler<HTMLDivElement> = (event) => {
    const scrolled = event.currentTarget.scrollTop > 0;
    if ((event.currentTarget.dataset.scrolled === "true") !== scrolled) {
      event.currentTarget.dataset.scrolled = scrolled ? "true" : "false";
    }
  };

  return (
    <div className="f-resource-scroll" tabIndex={0} role="region" aria-label={caption} onScroll={onScroll}>
      <table className="f-resource-table">
        <caption className="sr-only">{caption}</caption>
        <thead>
          <tr>{columns.map((column) => <th key={column.key} scope="col">{column.label}</th>)}</tr>
        </thead>
        <tbody>
          {entries.map(({ key, changed, flip }, index) => (
            <tr key={key} className={changed ? (flip ? "f-row-flash-a" : "f-row-flash-b") : undefined}>
              {columns.map((column) => column.rowHeader
                ? <th key={column.key} scope="row">{column.cell(rows[index])}</th>
                : <td key={column.key}>{column.cell(rows[index])}</td>)}
            </tr>
          ))}
        </tbody>
      </table>
    </div>
  );
}

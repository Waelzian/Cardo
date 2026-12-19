import { ChevronDown, ChevronRight, Search } from "lucide-react";
import { useMemo, useState, type ReactNode } from "react";
import type { ChangesetFieldChange } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "./Button";
import { DiffFieldList } from "./DiffFieldList";
import { EmptyState, StatusBadge, Tag } from "./Feedback";
import { FilterChips } from "./FilterChips";
import { Input, Select } from "./FormControls";
import { JsonMergeView } from "./JsonMergeView";
import "./DiffViewer.css";

export type DiffViewerEntry = {
  key: string;
  kind: string;
  name: string;
  id?: string;
  change: string;
  changes?: ChangesetFieldChange[];
  before?: unknown;
  after?: unknown;
  actions?: ReactNode;
};

type ChangeFilter = "all" | "added" | "modified" | "removed";

const CHANGE_TONE: Record<string, "success" | "danger" | "info"> = {
  added: "success",
  removed: "danger",
  modified: "info",
};

function pretty(value: unknown): string {
  if (value === undefined || value === null) {
    return "";
  }
  try {
    return JSON.stringify(value, null, 2) ?? "";
  } catch {
    return String(value);
  }
}

export function DiffViewer({
  entries,
  kindLabel,
  changeLabel,
  emptyTitle,
}: {
  entries: DiffViewerEntry[];
  kindLabel: (kind: string) => ReactNode;
  changeLabel: (change: string) => ReactNode;
  emptyTitle?: ReactNode;
}) {
  const { t } = useI18n();
  const [query, setQuery] = useState("");
  const [changeFilter, setChangeFilter] = useState<ChangeFilter>("all");
  const [kindFilter, setKindFilter] = useState("all");
  const [expanded, setExpanded] = useState<Set<string>>(new Set());
  const [modes, setModes] = useState<Record<string, "fields" | "json">>({});

  const counts = useMemo(() => ({
    all: entries.length,
    added: entries.filter((entry) => entry.change === "added").length,
    modified: entries.filter((entry) => entry.change === "modified").length,
    removed: entries.filter((entry) => entry.change === "removed").length,
  }), [entries]);
  const kinds = useMemo(() => [...new Set(entries.map((entry) => entry.kind))], [entries]);

  const filtered = useMemo(() => {
    const keyword = query.trim().toLowerCase();
    return entries.filter((entry) => {
      if (changeFilter !== "all" && entry.change !== changeFilter) return false;
      if (kindFilter !== "all" && entry.kind !== kindFilter) return false;
      if (!keyword) return true;
      return [entry.name, entry.id, entry.kind, entry.change, ...(entry.changes ?? []).map((item) => item.path)]
        .some((part) => (part ?? "").toLowerCase().includes(keyword));
    });
  }, [entries, changeFilter, kindFilter, query]);

  const toggle = (key: string) => {
    setExpanded((current) => {
      const next = new Set(current);
      if (next.has(key)) next.delete(key);
      else next.add(key);
      return next;
    });
  };

  const setAll = (open: boolean) => {
    setExpanded(open ? new Set(filtered.map((entry) => entry.key)) : new Set());
  };

  if (entries.length === 0) {
    return <EmptyState plain title={emptyTitle ?? t("common.diff.noChanges")} />;
  }

  return (
    <div className="f-diff-viewer">
      <div className="f-diff-toolbar">
        <FilterChips
          ariaLabel={t("common.diff.change")}
          value={changeFilter}
          onChange={setChangeFilter}
          items={[
            { value: "all", label: t("common.all"), count: counts.all },
            { value: "added", label: t("common.diff.added"), count: counts.added },
            { value: "modified", label: t("common.diff.modified"), count: counts.modified },
            { value: "removed", label: t("common.diff.removed"), count: counts.removed },
          ]}
        />
        <span className="f-diff-toolbar__spacer" />
        {kinds.length > 1 ? (
          <Select
            aria-label={t("common.diff.resource")}
            value={kindFilter}
            onChange={(event) => setKindFilter(event.target.value)}
          >
            <option value="all">{t("common.diff.kindAll")}</option>
            {kinds.map((kind) => (
              <option key={kind} value={kind}>{kindLabel(kind)}</option>
            ))}
          </Select>
        ) : null}
        <div className="f-diff-toolbar__search">
          <Search size={14} aria-hidden="true" />
          <Input
            type="search"
            aria-label={t("common.diff.searchPlaceholder")}
            placeholder={t("common.diff.searchPlaceholder")}
            value={query}
            onChange={(event) => setQuery(event.target.value)}
          />
        </div>
        <Button size="small" variant="quiet" onClick={() => setAll(true)}>
          {t("common.diff.expand")}
        </Button>
        <Button size="small" variant="quiet" onClick={() => setAll(false)}>
          {t("common.diff.collapse")}
        </Button>
      </div>

      {filtered.length === 0 ? (
        <EmptyState plain title={t("common.diff.noMatch")} />
      ) : (
        <div className="f-diff-list">
          {filtered.map((entry) => {
            const open = expanded.has(entry.key);
            const before = entry.change === "added" ? undefined : entry.before;
            const after = entry.change === "removed" ? undefined : entry.after;
            const hasRaw = before != null || after != null;
            const hasFields = Boolean(entry.changes?.length);
            const mode = modes[entry.key] ?? (hasFields ? "fields" : "json");
            return (
              <article className="f-diff-item" key={entry.key} data-open={open ? "true" : undefined}>
                <header className="f-diff-item__head">
                  <button
                    type="button"
                    className="f-diff-item__toggle"
                    aria-expanded={open}
                    aria-label={`${open ? t("common.diff.collapse") : t("common.diff.expand")} ${entry.name}`}
                    onClick={() => toggle(entry.key)}
                  >
                    {open ? <ChevronDown size={15} aria-hidden="true" /> : <ChevronRight size={15} aria-hidden="true" />}
                  </button>
                  <button type="button" className="f-diff-item__summary" onClick={() => toggle(entry.key)}>
                    <span className="f-diff-item__name">{entry.name || entry.id || "—"}</span>
                    {entry.id ? <small className="mono">{entry.id}</small> : null}
                  </button>
                  <span className="f-diff-item__meta">
                    <Tag tone="neutral">{kindLabel(entry.kind)}</Tag>
                    {hasFields ? (
                      <Tag tone="neutral" mono>{t("common.diff.fieldsCount", { count: entry.changes?.length ?? 0 })}</Tag>
                    ) : null}
                    <StatusBadge tone={CHANGE_TONE[entry.change] ?? "info"}>{changeLabel(entry.change)}</StatusBadge>
                  </span>
                  {entry.actions ? <div className="f-diff-item__actions">{entry.actions}</div> : null}
                </header>
                {open ? (
                  <div className="f-diff-item__body">
                    {hasFields && hasRaw ? (
                      <div className="f-diff-item__modes">
                        <FilterChips
                          size="small"
                          ariaLabel={t("common.diff.fields")}
                          value={mode}
                          onChange={(next) => setModes((current) => ({ ...current, [entry.key]: next }))}
                          items={[
                            { value: "fields", label: t("common.diff.fields") },
                            { value: "json", label: t("common.diff.json") },
                          ]}
                        />
                      </div>
                    ) : null}
                    {mode === "fields" && hasFields ? (
                      <DiffFieldList changes={entry.changes ?? []} />
                    ) : hasRaw ? (
                      <JsonMergeView before={pretty(before)} after={pretty(after)} />
                    ) : (
                      <p className="f-field__hint">{t("common.diff.noChanges")}</p>
                    )}
                  </div>
                ) : null}
              </article>
            );
          })}
        </div>
      )}
    </div>
  );
}

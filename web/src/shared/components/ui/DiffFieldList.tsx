import type { ChangesetFieldChange } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./DiffViewer.css";

export function formatDiffValue(value: unknown): string {
  if (value === undefined) {
    return "—";
  }
  if (value === null) {
    return "null";
  }
  if (typeof value === "string") {
    return value;
  }
  try {
    return JSON.stringify(value, null, 2) ?? String(value);
  } catch {
    return String(value);
  }
}

function changeLabelKey(change: string) {
  if (change === "added") return "common.diff.added" as const;
  if (change === "removed") return "common.diff.removed" as const;
  return "common.diff.modified" as const;
}

export function DiffFieldList({ changes }: { changes: ChangesetFieldChange[] }) {
  const { t } = useI18n();

  if (changes.length === 0) {
    return <p className="f-field__hint">{t("common.diff.noChanges")}</p>;
  }

  return (
    <div className="f-diff-fields">
      <div className="f-diff-fields__head" aria-hidden="true">
        <span>{t("common.diff.resource")}</span>
        <span>{t("common.diff.change")}</span>
        <span>{t("common.diff.before")}</span>
        <span>{t("common.diff.after")}</span>
      </div>
      {changes.map((change, index) => (
        <div className="f-diff-field" key={`${change.path}-${change.change}-${index}`}>
          <div className="f-diff-field__path">
            <code>{change.path || "(root)"}</code>
          </div>
          <span className="f-diff-field__change" data-change={change.change}>
            {t(changeLabelKey(change.change))}
          </span>
          <pre className="f-diff-field__value" data-change="removed">
            {change.change === "added" ? "—" : formatDiffValue(change.before)}
          </pre>
          <pre className="f-diff-field__value" data-change="added">
            {change.change === "removed" ? "—" : formatDiffValue(change.after)}
          </pre>
        </div>
      ))}
    </div>
  );
}

import CodeMirror from "@uiw/react-codemirror";
import type { Extension } from "@codemirror/state";
import { errorMessage } from "@/panel/api";
import type { ServerFileContent } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useTheme } from "@/shared/theme/theme";
import { formatBytes } from "../serverFormat";

export function FileEditorBody({
  loading,
  loadFailed,
  loadError,
  onRetry,
  data,
  readOnlyReason,
  canWrite,
  conflict,
  error,
  text,
  onText,
  language,
  readOnly,
  onReload,
  onSaveCopy,
  onCancelConflict,
}: {
  loading: boolean;
  loadFailed: boolean;
  loadError: unknown;
  onRetry: () => void;
  data: ServerFileContent | null;
  readOnlyReason: string | null;
  canWrite: boolean;
  conflict: boolean;
  error: string | null;
  text: string;
  onText: (value: string) => void;
  language: Extension[];
  readOnly: boolean;
  onReload: () => void;
  onSaveCopy: () => void;
  onCancelConflict: () => void;
}) {
  const { t } = useI18n();
  const theme = useTheme();

  if (loading) {
    return <FormSkeleton label={t("common.loading")} fields={4} columns={1} />;
  }

  if (loadFailed || !data) {
    return (
      <div className="f-load-error" role="alert">
        <p>{errorMessage(loadError)}</p>
        <Button size="small" onClick={onRetry}>{t("common.retry")}</Button>
      </div>
    );
  }

  return (
    <div className="f-stack">
      {readOnlyReason || !canWrite ? (
        <p className="f-notice" role="status">{readOnlyReason ?? t("servers.files.writeDisabled")}</p>
      ) : null}
      {conflict ? (
        <div className="f-notice f-notice--danger" role="alert">
          <strong>{t("servers.editor.conflictTitle")}</strong>
          <p>{t("servers.editor.conflictHint")}</p>
          <div className="f-dialog-actions">
            <Button size="small" variant="quiet" onClick={onReload}>
              {t("servers.editor.reload")}
            </Button>
            <Button size="small" variant="quiet" onClick={onSaveCopy}>
              {t("servers.editor.saveCopy")}
            </Button>
            <Button size="small" variant="quiet" onClick={onCancelConflict}>
              {t("common.cancel")}
            </Button>
          </div>
        </div>
      ) : null}
      {error ? <p className="f-form-error" role="alert">{error}</p> : null}
      <CodeMirror
        value={text}
        height="min(52vh, 520px)"
        theme={theme === "night" ? "dark" : "light"}
        extensions={language}
        readOnly={readOnly}
        basicSetup={{ lineNumbers: true, foldGutter: true, highlightActiveLine: !readOnly }}
        onChange={onText}
      />
      <p className="f-field__hint">
        {t("servers.editor.meta", {
          size: formatBytes(data.size),
          sha: data.sha256?.slice(0, 12) ?? "—",
          encoding: data.encoding || "utf-8",
        })}
      </p>
    </div>
  );
}

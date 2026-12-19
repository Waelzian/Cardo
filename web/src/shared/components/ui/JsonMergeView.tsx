import { json } from "@codemirror/lang-json";
import { MergeView } from "@codemirror/merge";
import { EditorState } from "@codemirror/state";
import { oneDark } from "@codemirror/theme-one-dark";
import { EditorView } from "@codemirror/view";
import { useEffect, useRef } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { useTheme } from "@/shared/theme/theme";
import "./JsonMergeView.css";

function readOnlyExtensions(night: boolean) {
  return [
    json(),
    EditorState.readOnly.of(true),
    EditorView.editable.of(false),
    EditorView.lineWrapping,
    ...(night ? [oneDark] : []),
  ];
}

/** 并排 diff：复用项目已有的 @codemirror/merge，展示资源配置变更前后的 JSON。 */
export function JsonMergeView({ before, after }: { before: string; after: string }) {
  const { t } = useI18n();
  const hostRef = useRef<HTMLDivElement>(null);
  const theme = useTheme();

  useEffect(() => {
    const host = hostRef.current;
    if (!host) {
      return;
    }

    const night = theme === "night";
    const view = new MergeView({
      parent: host,
      a: { doc: before, extensions: readOnlyExtensions(night) },
      b: { doc: after, extensions: readOnlyExtensions(night) },
      gutter: true,
      highlightChanges: true,
    });

    return () => {
      view.destroy();
      host.replaceChildren();
    };
  }, [before, after, theme]);

  return (
    <div className="f-json-merge-wrap">
      <div className="f-json-merge__labels" aria-hidden="true">
        <span>{t("common.diff.before")}</span>
        <span>{t("common.diff.after")}</span>
      </div>
      <div ref={hostRef} className="f-json-merge" />
    </div>
  );
}

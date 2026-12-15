import CodeMirror from "@uiw/react-codemirror";
import type { Extension } from "@codemirror/state";
import { ChevronDown, ChevronRight } from "lucide-react";
import { useEffect, useState } from "react";
import type { SyntheticEvent } from "react";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { languageForPath } from "@/shared/lib/codeMirrorLanguage";
import { useTheme } from "@/shared/theme/theme";

/** 默认折叠的只读源码区；展开后才加载 JSON 语言与编辑器实例。 */
export function ManifestSource({ source }: { source: string }) {
  const { t } = useI18n();
  const theme = useTheme();
  const [open, setOpen] = useState(false);
  const [extensions, setExtensions] = useState<Extension[]>([]);

  useEffect(() => {
    if (!open) {
      return;
    }

    let active = true;
    void languageForPath("manifest.json").then((result) => {
      if (active) {
        setExtensions(result);
      }
    });

    return () => {
      active = false;
    };
  }, [open]);

  function toggle(event: SyntheticEvent<HTMLDetailsElement>) {
    setOpen(event.currentTarget.open);
  }

  return (
    <details className="blueprint-source" onToggle={toggle}>
      <summary>
        {open
          ? <ChevronDown size={14} aria-hidden="true" />
          : <ChevronRight size={14} aria-hidden="true" />}
        <span>{t("apps.blueprint.source")}</span>
        <span className="blueprint-source__hint">{t("apps.blueprint.sourceHint")}</span>
      </summary>
      {open ? (
        <div className="blueprint-source__editor">
          <CodeMirror
            value={source}
            height="360px"
            readOnly
            theme={theme === "night" ? "dark" : "light"}
            extensions={extensions}
            basicSetup={{ lineNumbers: true, foldGutter: true, highlightActiveLine: false }}
          />
        </div>
      ) : null}
    </details>
  );
}

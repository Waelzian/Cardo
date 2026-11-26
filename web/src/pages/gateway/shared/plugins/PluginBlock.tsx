import { X } from "lucide-react";
import { useState, type ReactNode } from "react";
import { useI18n } from "@/i18n/I18nProvider";
import { PluginBadges } from "./PluginBadges";
import type { PluginItem } from "./pluginItem";
import type { SummaryPart } from "./pluginSummary";

type EditMode = "form" | "json";

/**
 * 一块插件积木：折叠时只占一行并给出关键值摘要，展开后才渲染表单。
 * 同一时间堆叠里只有一块展开，避免所有表单一起挤在一起。
 */
export function PluginBlock({
  item,
  open,
  attention,
  error,
  summary,
  onToggle,
  onRemove,
  renderForm,
  renderJson,
}: {
  item: PluginItem;
  open: boolean;
  attention: boolean;
  error?: string | null;
  summary: SummaryPart[];
  onToggle: () => void;
  onRemove: () => void;
  renderForm: () => ReactNode;
  renderJson: () => ReactNode;
}) {
  const { t } = useI18n();
  const [mode, setMode] = useState<EditMode>("form");
  const bodyId = `plugin-body-${item.name}`;

  return (
    <section className={`plugin-block${open ? " is-open" : ""}`}>
      <div className="plugin-block-head">
        <button
          type="button"
          id={`plugin-block-${item.name}`}
          className="plugin-block-toggle"
          aria-expanded={open}
          aria-controls={open ? bodyId : undefined}
          onClick={onToggle}
        >
          <span className="plugin-block-pivot" aria-hidden="true" />
          <span className="plugin-block-title">{item.title}</span>
          <code className="plugin-code">{item.name}</code>
          <PluginBadges name={item.name} max={2} className="plugin-block-badges" />
          {!open && summary.length > 0 ? (
            <span className="plugin-block-summary tnum">
              {summary
                .map((part) => (part.value ? `${part.label}=${part.value}` : part.label))
                .join(" · ")}
            </span>
          ) : null}
        </button>

        {attention ? <span className="tag tag--dim">{t("gateway.plugins.needsAttention")}</span> : null}

        {open ? (
          <span className="plugin-mode" role="group" aria-label={t("gateway.plugins.modeLabel")}>
            <button
              type="button"
              className="plugin-mode-btn"
              aria-pressed={mode === "form"}
              onClick={() => setMode("form")}
            >
              {t("gateway.plugins.modeForm")}
            </button>
            <button
              type="button"
              className="plugin-mode-btn"
              aria-pressed={mode === "json"}
              onClick={() => setMode("json")}
            >
              {t("gateway.plugins.modeJson")}
            </button>
          </span>
        ) : null}

        <button
          type="button"
          className="plugin-block-remove"
          onClick={onRemove}
          aria-label={t("gateway.plugins.removeNamed", { name: item.title })}
          title={t("gateway.plugins.removeNamed", { name: item.title })}
        >
          <X size={12} strokeWidth={1.5} aria-hidden="true" />
        </button>
      </div>

      {open ? (
        <div className="plugin-block-body" id={bodyId}>
          {error ? (
            <p className="plugin-note plugin-note--error" role="alert">
              {error}
            </p>
          ) : null}
          {item.note ? <p className="plugin-note">{item.note}</p> : null}
          {item.hasMetadata ? (
            <p className="hint">{t("gateway.plugins.metadataPartial")}</p>
          ) : null}
          {mode === "form" ? renderForm() : renderJson()}
        </div>
      ) : null}
    </section>
  );
}

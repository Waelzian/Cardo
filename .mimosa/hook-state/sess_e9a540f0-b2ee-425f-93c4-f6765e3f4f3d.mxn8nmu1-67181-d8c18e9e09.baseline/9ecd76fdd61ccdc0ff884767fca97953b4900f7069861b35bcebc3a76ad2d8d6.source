import { X } from "lucide-react";
import { useState, type ReactNode } from "react";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PluginBadges } from "./PluginBadges";
import type { PluginItem } from "./pluginItem";
import type { SummaryPart } from "./pluginSummary";
import "./PluginWorkbench.css";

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
    <section className={`f-plugin-block${open ? " is-open" : ""}`}>
      <div className="f-plugin-block-head">
        <button
          type="button"
          id={`plugin-block-${item.name}`}
          className="f-plugin-block-toggle"
          aria-expanded={open}
          aria-controls={open ? bodyId : undefined}
          onClick={onToggle}
        >
          <span className="f-plugin-pivot" aria-hidden="true" />
          <span className="f-plugin-block-title">{item.title}</span>
          <code className="f-plugin-code">{item.name}</code>
          <PluginBadges name={item.name} max={2} />
          {!open && summary.length > 0 ? (
            <span className="f-plugin-summary">
              {summary
                .map((part) => (part.value ? `${part.label}=${part.value}` : part.label))
                .join(" · ")}
            </span>
          ) : null}
        </button>

        {attention ? <StatusBadge tone="warning">{t("gateway.plugins.needsAttention")}</StatusBadge> : null}

        {open ? (
          <span className="f-plugin-mode" role="group" aria-label={t("gateway.plugins.modeLabel")}>
            <button
              type="button"
              aria-pressed={mode === "form"}
              onClick={() => setMode("form")}
            >
              {t("gateway.plugins.modeForm")}
            </button>
            <button
              type="button"
              aria-pressed={mode === "json"}
              onClick={() => setMode("json")}
            >
              {t("gateway.plugins.modeJson")}
            </button>
          </span>
        ) : null}

        <button
          type="button"
          className="f-plugin-remove"
          onClick={onRemove}
          aria-label={t("gateway.plugins.removeNamed", { name: item.title })}
          title={t("gateway.plugins.removeNamed", { name: item.title })}
        >
          <X size={12} strokeWidth={1.5} aria-hidden="true" />
        </button>
      </div>

      {open ? (
        <div className="f-plugin-block-body" id={bodyId}>
          {error ? (
            <p className="f-plugin-error" role="alert">{error}</p>
          ) : null}
          {item.note ? <p className="f-plugin-note">{item.note}</p> : null}
          {item.hasMetadata ? (
            <p className="f-plugin-hint">{t("gateway.plugins.metadataPartial")}</p>
          ) : null}
          {mode === "form" ? renderForm() : renderJson()}
        </div>
      ) : null}
    </section>
  );
}

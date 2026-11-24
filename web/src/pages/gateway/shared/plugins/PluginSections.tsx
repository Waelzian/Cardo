import type { ReactNode } from "react";
import { useI18n } from "@/i18n/I18nProvider";
import type { AvailabilityReason } from "./pluginModel";
import { usePluginReasonText } from "./pluginReason";

export function PluginUnavailableNotice({
  entries,
  onRemove,
}: {
  entries: [string, AvailabilityReason][];
  onRemove: () => void;
}) {
  const { t } = useI18n();
  const reasonText = usePluginReasonText();

  if (entries.length === 0) {
    return null;
  }

  return (
    <div className="plugin-warning" role="alert">
      <p>{t("gateway.plugins.unavailableTitle")}</p>
      <ul>
        {entries.map(([name, reason]) => (
          <li key={name}>
            <b>{name}</b> — {reasonText(reason)}
          </li>
        ))}
      </ul>
      <button type="button" className="btn btn-small" onClick={onRemove}>
        {t("gateway.plugins.removeUnavailable")}
      </button>
    </div>
  );
}

export type PluginSectionKey = "enabled" | "typed" | "schema" | "blocked";

export type PluginSectionData<T> = {
  key: PluginSectionKey;
  title: string;
  cards: T[];
};

export function PluginSectionList<T>({
  sections,
  collapsed,
  onToggle,
  renderCard,
}: {
  sections: PluginSectionData<T>[];
  collapsed: Record<PluginSectionKey, boolean>;
  onToggle: (key: PluginSectionKey) => void;
  renderCard: (card: T) => ReactNode;
}) {
  return (
    <>
      {sections.map((section) => (
        section.cards.length === 0 ? null : (
          <section className="plugin-section" key={section.key}>
            <button
              type="button"
              className="plugin-section-head"
              aria-expanded={!collapsed[section.key]}
              onClick={() => onToggle(section.key)}
            >
              <span className="plugin-section-caret" aria-hidden>
                {collapsed[section.key] ? "+" : "−"}
              </span>
              <span className="plugin-section-title">{section.title}</span>
              <span className="toolbar-count tnum">{section.cards.length}</span>
            </button>
            {collapsed[section.key] ? null : (
              <div className="plugin-section-body">{section.cards.map(renderCard)}</div>
            )}
          </section>
        )
      ))}
    </>
  );
}

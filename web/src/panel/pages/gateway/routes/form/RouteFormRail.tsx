import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import "../RoutesWorkspace.css";

export type RouteSectionKey =
  | "basics"
  | "match"
  | "protection"
  | "traffic"
  | "stream"
  | "plugins";

export type RouteSection = {
  key: RouteSectionKey;
  labelKey: MessageKey;
  /** 该章节仍有校验问题，保存前需要修正。 */
  flag?: boolean;
};

/** 接入规则表单的章节导航；窄屏时自动变成横向标签条。 */
export function RouteFormRail({
  sections,
  active,
  ariaLabel,
  needsFixLabel,
  onSelect,
}: {
  sections: RouteSection[];
  active: RouteSectionKey;
  ariaLabel: string;
  needsFixLabel: string;
  onSelect: (key: RouteSectionKey) => void;
}) {
  const { t } = useI18n();

  return (
    <nav className="routes-rail" aria-label={ariaLabel}>
      {sections.map((section) => (
        <button
          key={section.key}
          type="button"
          className="routes-rail-item"
          aria-current={active === section.key ? "true" : undefined}
          onClick={() => onSelect(section.key)}
        >
          <span>{t(section.labelKey)}</span>
          {section.flag ? <StatusBadge tone="warning">{needsFixLabel}</StatusBadge> : null}
        </button>
      ))}
    </nav>
  );
}

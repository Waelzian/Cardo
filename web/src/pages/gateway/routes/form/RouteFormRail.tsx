import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";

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
    <nav className="form-rail" aria-label={ariaLabel}>
      {sections.map((section) => (
        <button
          key={section.key}
          type="button"
          className="form-rail-item"
          aria-current={active === section.key ? "true" : undefined}
          onClick={() => onSelect(section.key)}
        >
          <span>{t(section.labelKey)}</span>
          {section.flag ? <span className="tag tag--dim">{needsFixLabel}</span> : null}
        </button>
      ))}
    </nav>
  );
}

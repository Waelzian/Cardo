import type { MessageKey } from "@/i18n/messages";
import { useI18n } from "@/i18n/I18nProvider";
import { pluginBadges, type PluginBadgeKey } from "./pluginBadgeRules";

const BADGE_KEYS: Record<PluginBadgeKey, MessageKey> = {
  routeOnly: "gateway.plugins.badge.routeOnly",
  apiKey: "gateway.plugins.badge.apiKey",
  rewritesErrors: "gateway.plugins.badge.rewritesErrors",
  kafkaUpstream: "gateway.plugins.badge.kafkaUpstream",
  wsUpstream: "gateway.plugins.badge.wsUpstream",
  external: "gateway.plugins.badge.external",
  avoidProduction: "gateway.plugins.badge.avoidProduction",
};

/** 小号边界徽标；最多显示 max 个，避免挤占标题。 */
export function PluginBadges({
  name,
  max = 2,
  className,
}: {
  name: string;
  max?: number;
  className?: string;
}) {
  const { t } = useI18n();
  const badges = pluginBadges(name).slice(0, max);

  if (badges.length === 0) {
    return null;
  }

  return (
    <span className={className ? `plugin-badges ${className}` : "plugin-badges"}>
      {badges.map((badge) => (
        <span key={badge} className="tag tag--dim">
          {t(BADGE_KEYS[badge])}
        </span>
      ))}
    </span>
  );
}

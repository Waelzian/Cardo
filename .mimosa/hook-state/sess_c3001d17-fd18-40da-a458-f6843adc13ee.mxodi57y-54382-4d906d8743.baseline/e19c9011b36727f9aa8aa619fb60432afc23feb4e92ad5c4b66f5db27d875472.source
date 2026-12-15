import type { MessageKey } from "@/shared/i18n/messages";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { pluginBadges, type PluginBadgeKey } from "./pluginBadgeRules";
import "./PluginWorkbench.css";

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
    <span className={className ? `f-plugin-badges ${className}` : "f-plugin-badges"}>
      {badges.map((badge) => (
        <StatusBadge key={badge}>{t(BADGE_KEYS[badge])}</StatusBadge>
      ))}
    </span>
  );
}

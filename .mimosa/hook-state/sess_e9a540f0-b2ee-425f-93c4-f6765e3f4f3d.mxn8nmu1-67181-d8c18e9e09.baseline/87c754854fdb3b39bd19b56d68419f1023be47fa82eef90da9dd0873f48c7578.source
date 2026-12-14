import type { ReactNode } from "react";
import { Boxes, Database, Network, Package, ShieldCheck, Zap } from "lucide-react";
import type { MessageKey } from "@/shared/i18n/messages";

export type AppCategory = "database" | "cache" | "gateway" | "identity" | "other";

const RULES: Array<[RegExp, AppCategory]> = [
  [/(postgres|mysql|maria|mongo|clickhouse|influx|sqlite|mssql|oracle)/, "database"],
  [/(redis|valkey|memcach|keydb|dragonfly)/, "cache"],
  [/(apisix|nginx|traefik|envoy|haproxy|caddy|kong)/, "gateway"],
  [/(cardo|idp|keycloak|authentik|dex|oauth|auth)/, "identity"],
];

const ICONS: Record<AppCategory, typeof Boxes> = {
  database: Database,
  cache: Zap,
  gateway: Network,
  identity: ShieldCheck,
  other: Package,
};

/** 按 slug / 名称做轻量分类；未命中时归为通用容器，不臆测技术栈。 */
export function appCategory(slug: string, name?: string | null): AppCategory {
  const haystack = `${slug} ${name ?? ""}`.toLowerCase();
  return RULES.find(([pattern]) => pattern.test(haystack))?.[1] ?? "other";
}

export function appIcon(category: AppCategory): ReactNode {
  const Icon = ICONS[category];
  return <Icon size={20} strokeWidth={1.75} aria-hidden="true" />;
}

export function categoryKey(category: AppCategory): MessageKey {
  return `apps.category.${category}` as MessageKey;
}

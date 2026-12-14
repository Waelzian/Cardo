import { useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { appsApi } from "@/panel/api";
import type { GatewayExposureItem } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";

/** 按来源（节点/容器/部署）回查已暴露的网关路由，可撤回。 */
export function UseExposures({ sourceType, sourceId, canManage, refreshKey = 0 }: {
  sourceType: "node" | "container" | "deployment";
  sourceId: string;
  canManage: boolean;
  refreshKey?: number;
}) {
  const { t } = useI18n();
  const [pending, setPending] = useState<string | null>(null);

  const list = useQuery({
    queryKey: ["exposures", sourceType, sourceId, refreshKey],
    queryFn: () => appsApi.exposures.list(sourceType, sourceId),
    refetchInterval: 30_000,
  });

  const items = list.data?.items ?? [];
  if (items.length === 0) {
    return null;
  }

  const remove = async (item: GatewayExposureItem) => {
    setPending(item.routeId);
    try {
      await appsApi.exposures.remove(item.routeId);
      await list.refetch();
    } finally {
      setPending(null);
    }
  };

  return (
    <ul className="expose-related">
      {items.map((item) => (
        <li key={item.routeId} className="expose-related__item">
          <div>
            <a className="expose-related__name"
              href={`/gateway/routes?dep=${item.gatewayDeploymentId}&routeId=${item.routeId}`}>
              {item.routeName}
            </a>
            <p className="servers-mono expose-related__meta">
              {item.hosts.length > 0 ? item.hosts.join(", ") : "*"}
              {item.kind === "stream" ? `:${item.listenPort}` : item.paths.join(", ")}
              {" → "}
              {item.upstreamHost}:{item.upstreamPort}
            </p>
          </div>
          <div className="expose-related__actions">
            <StatusBadge tone={item.enabled ? "success" : "neutral"}>{item.protection}</StatusBadge>
            {canManage ? (
              <Button size="small" variant="danger" busy={pending === item.routeId}
                onClick={() => { void remove(item); }}>
                {t("expose.remove")}
              </Button>
            ) : null}
          </div>
        </li>
      ))}
    </ul>
  );
}

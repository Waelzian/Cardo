import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ExternalLink, Unplug } from "lucide-react";
import { Link, useNavigate } from "react-router-dom";
import { appsApi, errorMessage } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { protectionLabel } from "../servers/containers/containerFormat";
import "../servers/containers/containers.css";

/** 部署详情里的网关关联：列出由一键暴露创建的路由，并允许撤回。 */
export function DeploymentExposures({ deploymentId, canManage }: {
  deploymentId: string;
  canManage: boolean;
}) {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();

  const list = useQuery({
    queryKey: ["deployment-exposures", deploymentId],
    queryFn: () => appsApi.exposures.list("deployment", deploymentId),
    refetchInterval: 30_000,
  });

  const remove = useMutation({
    mutationFn: (routeId: string) => appsApi.exposures.remove(routeId),
    onSuccess: () => {
      notify("success", t("expose.removed"));
      void queryClient.invalidateQueries({ queryKey: ["deployment-exposures", deploymentId] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const items = list.data?.items ?? [];
  if (items.length === 0) {
    return null;
  }

  return (
    <section className="apps-section" aria-labelledby="deployment-exposures">
      <h2 id="deployment-exposures">{t("expose.relatedTitle")}</h2>
      <ul className="expose-related">
        {items.map((item) => (
          <li key={item.routeId} className="expose-related__item">
            <div>
              <Link to={`/gateway/routes?dep=${item.gatewayDeploymentId}&routeId=${item.routeId}`} className="expose-related__name">
                {item.routeName}
              </Link>
              <p className="servers-mono expose-related__meta">
                {item.hosts.length > 0 ? item.hosts.join(", ") : "*"}
                {item.kind === "stream" ? `:${item.listenPort}` : item.paths.join(", ")}
                {" → "}
                {item.upstreamHost}:{item.upstreamPort}
              </p>
            </div>
            <div className="expose-related__actions">
              <StatusBadge tone={item.enabled ? "success" : "neutral"}>
                {protectionLabel(item.protection, lang)}
              </StatusBadge>
              <Button size="small" variant="quiet"
                onClick={() => navigate(`/gateway/routes?dep=${item.gatewayDeploymentId}&routeId=${item.routeId}`)}>
                <ExternalLink size={14} aria-hidden="true" />{t("expose.openRoute")}
              </Button>
              {canManage ? (
                <Button size="small" variant="danger" busy={remove.isPending} onClick={() => remove.mutate(item.routeId)}>
                  <Unplug size={14} aria-hidden="true" />{t("expose.remove")}
                </Button>
              ) : null}
            </div>
          </li>
        ))}
      </ul>
    </section>
  );
}

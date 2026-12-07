import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Play, RotateCw, Square } from "lucide-react";
import type { ReactNode } from "react";
import { useNavigate } from "react-router-dom";
import { appsApi, errorMessage } from "@/panel/api";
import { useSession } from "@/panel/hooks/panelSession";
import type { AppDeploymentSummary, Server } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, ListSkeleton, StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatRelative } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { useAppLabels } from "../../apps/appsFormat";
import "./ServerAppsTab.css";

type QuickAction = "start" | "stop" | "restart";

const TRANSIENT = new Set(["pending_approval", "deploying", "removing"]);

export function ServerAppsTab({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const labels = useAppLabels();
  const { user } = useSession();
  const { notify } = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const canDeploy = hasPermission(user, "apps.deploy");

  const list = useQuery({
    queryKey: ["node-deployments", server.id],
    queryFn: () => appsApi.deployments.list({ nodeId: server.id, page: 1, pageSize: 50 }),
    refetchInterval: 15_000,
  });

  const operation = useMutation({
    mutationFn: (input: { id: string; action: QuickAction }) =>
      appsApi.deployments.requestOperation(input.id, { action: input.action }),
    onSuccess: () => {
      notify("success", t("servers.apps.operationRequested"));
      void queryClient.invalidateQueries({ queryKey: ["node-deployments", server.id] });
      void queryClient.invalidateQueries({ queryKey: ["app-deployments"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const items = list.data?.items ?? [];
  const pendingId = operation.isPending ? operation.variables?.id : undefined;

  return (
    <section className="node-apps">
      <div className="node-apps__head">
        <div>
          <h2>{t("servers.apps.title")}</h2>
          <p>{t("servers.apps.subtitle")}</p>
        </div>
        <Button variant="primary" onClick={() => navigate(`/apps?nodeId=${server.id}`)}>
          {t("servers.apps.deploy")}
        </Button>
      </div>

      {list.isLoading ? (
        <ListSkeleton label={t("common.loading")} rows={4} />
      ) : list.isError && !list.data ? (
        <div className="f-load-error" role="alert">
          <h2>{t("common.loadFailed")}</h2>
          <Button size="small" onClick={() => { void list.refetch(); }}>{t("common.retry")}</Button>
        </div>
      ) : items.length === 0 ? (
        <EmptyState
          title={t("servers.apps.empty")}
          description={t("servers.apps.emptyHint")}
          action={(
            <Button variant="secondary" onClick={() => navigate(`/apps?nodeId=${server.id}`)}>
              {t("servers.apps.browse")}
            </Button>
          )}
        />
      ) : (
        <ul className="node-apps__list">
          {items.map((row) => (
            <li key={row.id} className="node-app">
              <div className="node-app__main">
                <button
                  type="button"
                  className="node-app__name"
                  onClick={() => navigate(`/nodes/deployments/${row.id}`)}
                >
                  {row.name}
                </button>
                <p className="node-app__meta">
                  <span>{row.packageName}</span>
                  <span className="mono">{row.packageVersion}</span>
                  <span className="mono">{portsLabel(row)}</span>
                  <span>{formatRelative(row.updatedAt, lang)}</span>
                </p>
              </div>

              <div className="node-app__status">
                <StatusBadge tone={labels.statusTone(row.status)}>{labels.status(row.status)}</StatusBadge>
                <StatusBadge tone={labels.healthTone(row.health)}>{labels.health(row.health)}</StatusBadge>
              </div>

              <div className="node-app__actions">
                {row.status === "stopped" || row.status === "failed" ? (
                  <ActionButton
                    label={t("apps.operation.start")}
                    icon={<Play size={14} aria-hidden="true" />}
                    disabled={!canDeploy || TRANSIENT.has(row.status) || pendingId === row.id}
                    busy={pendingId === row.id && operation.variables?.action === "start"}
                    onClick={() => operation.mutate({ id: row.id, action: "start" })}
                  />
                ) : null}
                {row.status === "running" ? (
                  <>
                    <ActionButton
                      label={t("apps.operation.stop")}
                      icon={<Square size={13} aria-hidden="true" />}
                      disabled={!canDeploy || pendingId === row.id}
                      busy={pendingId === row.id && operation.variables?.action === "stop"}
                      onClick={() => operation.mutate({ id: row.id, action: "stop" })}
                    />
                    <ActionButton
                      label={t("apps.operation.restart")}
                      icon={<RotateCw size={14} aria-hidden="true" />}
                      disabled={!canDeploy || pendingId === row.id}
                      busy={pendingId === row.id && operation.variables?.action === "restart"}
                      onClick={() => operation.mutate({ id: row.id, action: "restart" })}
                    />
                  </>
                ) : null}
              </div>
            </li>
          ))}
        </ul>
      )}
    </section>
  );
}

function ActionButton({ label, icon, disabled, busy, onClick }: {
  label: string;
  icon: ReactNode;
  disabled: boolean;
  busy: boolean;
  onClick: () => void;
}) {
  return (
    <button
      type="button"
      className="node-app__action"
      title={label}
      aria-label={label}
      disabled={disabled}
      aria-busy={busy}
      onClick={onClick}
    >
      {icon}
    </button>
  );
}

function portsLabel(row: AppDeploymentSummary): string {
  return row.ports.map((port) => `${port.hostPort}:${port.containerPort}/${port.protocol}`).join(" · ") || "—";
}

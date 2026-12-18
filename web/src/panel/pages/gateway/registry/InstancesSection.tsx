import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, instancesApi } from "@/panel/api";
import type { GatewayEndpoint, GatewayInstance } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { InstanceCapabilityMatrix } from "./InstanceCapabilityMatrix";
import { InstanceEnrollmentCommandDialog } from "./InstanceEnrollmentCommandDialog";
import { InstanceFormDialog } from "./InstanceFormDialog";

/** 网关详情里的实例列表：健康、角色、Agent 模式与 admin/metrics 端点。 */
export function InstancesSection({
  deploymentId,
  deploymentKind,
  canWrite,
}: {
  deploymentId: string;
  deploymentKind: "managed" | "external";
  canWrite: boolean;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [formOpen, setFormOpen] = useState(false);
  const [editing, setEditing] = useState<GatewayInstance | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<GatewayInstance | null>(null);
  const [enrollTarget, setEnrollTarget] = useState<GatewayInstance | null>(null);

  const instances = useQuery({
    queryKey: ["gateway-instances", deploymentId],
    queryFn: () => instancesApi.list(deploymentId),
    staleTime: 10_000,
  });

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-instances", deploymentId] });
    queryClient.invalidateQueries({ queryKey: ["gateway-registry-item"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-registry"] });
  };

  const remove = useMutation({
    mutationFn: (id: string) => instancesApi.remove(id),
    onSuccess: () => {
      notify("success", t("gateway.instances.deleted"));
      setDeleteTarget(null);
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const retrySidecar = useMutation({
    mutationFn: (id: string) => instancesApi.retrySidecar(id),
    onSuccess: (res) => {
      notify(res.triggered ? "success" : "info", res.message);
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const items = instances.data?.items ?? [];

  return (
    <WorkspaceSection
      title={t("gateway.instances.title")}
      description={t("gateway.instances.description")}
      actions={canWrite ? (
        <Button size="small" variant="secondary" onClick={() => { setEditing(null); setFormOpen(true); }}>
          {t("gateway.instances.add")}
        </Button>
      ) : null}
    >
      {instances.isError ? (
        <p className="f-task-alert" role="alert">{errorMessage(instances.error)}</p>
      ) : items.length === 0 ? (
        <p className="f-notice">{t("gateway.instances.empty")}</p>
      ) : (
        <div className="instance-list">
          {items.map((instance) => (
            <article className="instance-row" key={instance.id}>
              <div className="instance-row__main">
                <strong>{instance.name}</strong>
                <span className="instance-row__tag">{t(`gateway.instances.role.${instance.role}`)}</span>
                <span className={`instance-row__health instance-row__health--${instance.lastHealthStatus}`}>
                  {instance.lastHealthStatus}
                </span>
              </div>
              <dl className="instance-row__meta">
                {deploymentKind === "managed" ? (
                  <div>
                    <dt>{t("gateway.instances.column.agent")}</dt>
                    <dd>{t(`gateway.instances.agentMode.${instance.agentMode}`)}{instance.agentId ? ` · ${instance.agentId.slice(0, 8)}` : ""}</dd>
                  </div>
                ) : null}
                <div>
                  <dt>{t("gateway.instances.column.admin")}</dt>
                  <dd className="mono">{endpointLabel(instance, "admin")}</dd>
                </div>
                <div>
                  <dt>{t("gateway.instances.column.metrics")}</dt>
                  <dd className="mono">{endpointLabel(instance, "metrics")}</dd>
                </div>
                <div>
                  <dt>{t("gateway.instances.column.runtime")}</dt>
                  <dd className="mono">
                    {instance.runtimeResourceRef ?? instance.runtimeProvider ?? "—"}
                    {instance.streamPortRangeStart !== null
                      ? ` · ${instance.streamPortRangeStart}-${instance.streamPortRangeEnd ?? instance.streamPortRangeStart}`
                      : ""}
                  </dd>
                </div>
              </dl>
              {instance.runtimeValidationError ? (
                <p className="f-task-alert" role="alert">
                  {t(`gateway.instances.validation.${instance.runtimeValidationError}` as MessageKey)}
                </p>
              ) : null}
              {deploymentKind === "managed" &&
              (instance.agentMode === "external" || instance.agentMode === "sidecar") &&
              !instance.agentId ? (
                <div className="instance-row__agent">
                  <span className="f-field__hint">
                    {t(
                      instance.agentMode === "sidecar"
                        ? "gateway.instances.agentSidecarPending"
                        : "gateway.instances.agentNotEnrolled",
                    )}
                  </span>
                  {canWrite ? (
                    <div className="instance-row__actions">
                      {instance.agentMode === "sidecar" ? (
                        <Button
                          size="small"
                          variant="primary"
                          busy={retrySidecar.isPending && retrySidecar.variables === instance.id}
                          disabled={retrySidecar.isPending}
                          onClick={() => retrySidecar.mutate(instance.id)}
                        >
                          {t(
                            retrySidecar.isPending && retrySidecar.variables === instance.id
                              ? "gateway.instances.retryingSidecar"
                              : "gateway.instances.retrySidecar",
                          )}
                        </Button>
                      ) : null}
                      <Button size="small" variant="secondary" onClick={() => setEnrollTarget(instance)}>
                        {t("gateway.instances.enrollmentCommand")}
                      </Button>
                    </div>
                  ) : null}
                </div>
              ) : null}
              <details className="instance-row__capabilities">
                <summary>{t("gateway.instances.capabilities.title")}</summary>
                <InstanceCapabilityMatrix instanceId={instance.id} />
              </details>
              {canWrite ? (
                <div className="instance-row__actions">
                  <Button size="small" variant="quiet" onClick={() => { setEditing(instance); setFormOpen(true); }}>
                    {t("gateway.instances.edit")}
                  </Button>
                  <Button size="small" variant="danger" onClick={() => setDeleteTarget(instance)}>
                    {t("gateway.instances.delete")}
                  </Button>
                </div>
              ) : null}
            </article>
          ))}
        </div>
      )}

      {formOpen ? (
        <InstanceFormDialog
          deploymentId={deploymentId}
          instance={editing}
          onClose={() => setFormOpen(false)}
          onSaved={() => {
            setFormOpen(false);
            invalidate();
          }}
        />
      ) : null}

      {enrollTarget ? (
        <InstanceEnrollmentCommandDialog
          instanceId={enrollTarget.id}
          onClose={() => setEnrollTarget(null)}
        />
      ) : null}

      {deleteTarget ? (
        <ConfirmDialog
          title={t("gateway.instances.deleteTitle")}
          message={t("gateway.instances.deleteConfirm", { name: deleteTarget.name })}
          confirmLabel={t("gateway.instances.delete")}
          busy={remove.isPending}
          onClose={() => setDeleteTarget(null)}
          onConfirm={() => remove.mutate(deleteTarget.id)}
        />
      ) : null}
    </WorkspaceSection>
  );
}

function endpointLabel(instance: GatewayInstance, role: GatewayEndpoint["role"]): string {
  const endpoint = instance.endpoints.find((item) => item.role === role);
  if (!endpoint) return "—";
  const port = endpoint.port === 80 || endpoint.port === 443 ? "" : `:${endpoint.port}`;
  return `${endpoint.scheme}://${endpoint.host}${port}${endpoint.path || ""}`;
}

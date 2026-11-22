import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { deploymentsApi, environmentsApi, errorMessage } from "@/api";
import type {
  CloneResult,
  CredentialSummary,
  DeploymentProbe,
  DeploymentSummary,
  GatewayEnvironment,
} from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { Tabs } from "@/components/layout/Tabs";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { StatusMark } from "@/components/ui/StatusMark";
import { useToast } from "@/components/ui/Toast";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { CloneDialog } from "./CloneDialog";
import { CredentialsDialog } from "./CredentialsDialog";
import { DeploymentFormDialog } from "./DeploymentFormDialog";
import { DeploymentLeaf } from "./DeploymentLeaf";
import { DeploymentsTable } from "./DeploymentsTable";
import { EnvironmentFormDialog } from "./EnvironmentFormDialog";
import { EnvironmentLeaf } from "./EnvironmentLeaf";
import { EnvironmentsTable } from "./EnvironmentsTable";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";

type Tab = "environments" | "deployments";

export function EnvironmentsPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const labels = useGatewayLabels();
  const [tab, setTab] = useState<Tab>("environments");
  const [envForm, setEnvForm] = useState<{ environment: GatewayEnvironment | null } | null>(null);
  const [depForm, setDepForm] = useState<{ deployment: DeploymentSummary | null } | null>(null);
  const [credentialsFor, setCredentialsFor] = useState<string | null>(null);
  const [cloneSource, setCloneSource] = useState<DeploymentSummary | null>(null);
  const [confirm, setConfirm] = useState<
    { kind: "environment"; target: GatewayEnvironment } | { kind: "deployment"; target: DeploymentSummary } | null
  >(null);
  const [probes, setProbes] = useState<Record<string, DeploymentProbe>>({});

  const canWrite = hasPermission(user, "gateway.write");
  const environment = scope.environments.find((item) => item.id === scope.envId) ?? null;
  const deployment = scope.deployments.find((item) => item.id === scope.depId) ?? null;
  const health = labels.health(deployment?.lastHealthStatus ?? "unknown");
  const applied = labels.release(deployment?.appliedReleaseId ? "converged" : null);

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-environments"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    queryClient.invalidateQueries({ queryKey: ["overview"] });
  };

  const remove = useMutation({
    mutationFn: () =>
      confirm?.kind === "environment"
        ? environmentsApi.remove(confirm.target.id)
        : deploymentsApi.remove((confirm as { target: DeploymentSummary }).target.id),
    onSuccess: () => {
      notify(
        "success",
        t(
          confirm?.kind === "environment"
            ? "gateway.environments.deleted"
            : "gateway.environments.deploymentDeleted",
        ),
      );
      setConfirm(null);
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const probe = useMutation({
    mutationFn: (id: string) => deploymentsApi.probe(id),
    onSuccess: (result, id) => {
      setProbes((current) => ({ ...current, [id]: result }));
      notify(
        "success",
        t("gateway.environments.probed", { status: labels.health(result.healthStatus).label }),
      );
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const totalDeployments = scope.environments.reduce((sum, item) => sum + item.deploymentCount, 0);

  return (
    <div className="page">
      <PageHeader
        title={t("gateway.environments.title")}
        subtitle={t("gateway.environments.subtitle")}
        actions={
          canWrite ? (
            <button
              type="button"
              className="btn btn-primary"
              onClick={() =>
                tab === "environments"
                  ? setEnvForm({ environment: null })
                  : environment
                    ? setDepForm({ deployment: null })
                    : setEnvForm({ environment: null })
              }
            >
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t(
                tab === "environments"
                  ? "gateway.environments.newEnvironment"
                  : "gateway.environments.newDeployment",
              )}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("gateway.environments.summary.environments"), value: scope.environments.length },
          { label: t("gateway.environments.summary.deployments"), value: totalDeployments },
          { label: t("gateway.environments.summary.health"), value: deployment ? health.label : "—" },
          { label: t("gateway.environments.summary.latest"), value: deployment ? applied.label : "—" },
        ]}
      />

      <Tabs
        value={tab}
        onChange={setTab}
        ariaLabel={t("gateway.environments.title")}
        items={[
          { key: "environments", label: t("gateway.environments.tabEnvironments"), count: scope.environments.length },
          { key: "deployments", label: t("gateway.environments.tabDeployments"), count: scope.deployments.length },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("gateway.environments.title")}>
          {scope.environments.length === 0 ? (
            <GatewayScopeEmpty needsDeployment={false} />
          ) : tab === "environments" ? (
            <EnvironmentsTable
              rows={scope.environments}
              selectedId={scope.envId}
              onSelect={(id) => scope.setEnv(id)}
            />
          ) : (
            <DeploymentsTable
              rows={scope.deployments}
              selectedId={scope.depId}
              onSelect={(id) => scope.setDep(id)}
            />
          )}
        </section>

        {tab === "environments" && environment ? (
          <EnvironmentLeaf
            key={environment.id}
            environment={environment}
            canWrite={canWrite}
            onEdit={() => setEnvForm({ environment })}
            onDelete={() => setConfirm({ kind: "environment", target: environment })}
          />
        ) : tab === "deployments" && deployment ? (
          <DeploymentLeaf
            key={deployment.id}
            deployment={deployment}
            probe={probes[deployment.id]}
            canWrite={canWrite}
            probing={probe.isPending && probe.variables === deployment.id}
            onEdit={() => setDepForm({ deployment })}
            onRotate={() => setCredentialsFor(deployment.id)}
            onProbe={() => probe.mutate(deployment.id)}
            onClone={() => setCloneSource(deployment)}
            onDelete={() => setConfirm({ kind: "deployment", target: deployment })}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("gateway.environments.deploymentEmpty")}</h2>
            <p>{t("gateway.noDeploymentHint")}</p>
          </aside>
        )}
      </div>

      {envForm ? (
        <EnvironmentFormDialog
          environment={envForm.environment}
          onClose={() => setEnvForm(null)}
          onSaved={(saved) => {
            setEnvForm(null);
            scope.setEnv(saved.id);
            invalidate();
          }}
        />
      ) : null}

      {depForm && environment ? (
        <DeploymentFormDialog
          environmentId={environment.id}
          deployment={depForm.deployment}
          onClose={() => setDepForm(null)}
          onSaved={(saved) => {
            setDepForm(null);
            scope.setDep(saved.id);
            invalidate();
          }}
        />
      ) : null}

      {credentialsFor ? (
        <CredentialsDialog
          deploymentId={credentialsFor}
          onClose={() => setCredentialsFor(null)}
          onSaved={(_summary: CredentialSummary) => {
            setCredentialsFor(null);
            invalidate();
          }}
        />
      ) : null}

      {cloneSource ? (
        <CloneDialog
          source={cloneSource}
          deployments={scope.deployments}
          onClose={() => setCloneSource(null)}
          onCloned={(_result: CloneResult) => {
            setCloneSource(null);
            invalidate();
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={
            confirm.kind === "environment"
              ? t("gateway.environments.tabEnvironments")
              : t("gateway.environments.tabDeployments")
          }
          message={t(
            confirm.kind === "environment"
              ? "gateway.environments.deleteEnvConfirm"
              : "gateway.environments.deleteDeploymentConfirm",
          )}
          busy={remove.isPending}
          onConfirm={() => remove.mutate()}
          onClose={() => setConfirm(null)}
        />
      ) : null}

      {deployment ? (
        <span className="sr-only" aria-live="polite">
          <StatusMark status={health.status} label={health.label} />
        </span>
      ) : null}
    </div>
  );
}

import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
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
import { useToast } from "@/components/ui/Toast";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { CloneDialog } from "./CloneDialog";
import { CredentialsDialog } from "./CredentialsDialog";
import { DeploymentFormDialog } from "./DeploymentFormDialog";
import { DeploymentSecurityDialog } from "./DeploymentSecurityDialog";
import { EnvironmentsLeafPanel } from "./EnvironmentsLeafPanel";
import { EnvironmentsListCard } from "./EnvironmentsListCard";
import { EnvironmentFormDialog } from "./EnvironmentFormDialog";
import { RestoreDeploymentDialog } from "./RestoreDeploymentDialog";
import { useGatewayLabels } from "../shared/gatewayFormat";

type Tab = "environments" | "deployments";
export function EnvironmentsPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const labels = useGatewayLabels();
  const [tab, setTab] = useState<Tab>("environments");
  const [envForm, setEnvForm] = useState<{ environment: GatewayEnvironment | null } | null>(null);
  const [depForm, setDepForm] = useState<{ deployment: DeploymentSummary | null } | null>(null);
  const [credentialsFor, setCredentialsFor] = useState<string | null>(null);
  const [cloneSource, setCloneSource] = useState<DeploymentSummary | null>(null);
  const [securityFor, setSecurityFor] = useState<DeploymentSummary | null>(null);
  const [confirm, setConfirm] = useState<
    | { kind: "environment"; target: GatewayEnvironment }
    | { kind: "offline"; target: DeploymentSummary }
    | null
  >(null);
  const [probes, setProbes] = useState<Record<string, DeploymentProbe>>({});
  const [restoreOpen, setRestoreOpen] = useState(false);
  const canWrite = hasPermission(user, "gateway.write");
  const canOffline = canWrite && hasPermission(user, "gateway.publish");
  const environment = scope.environments.find((item) => item.id === scope.envId) ?? null;
  const deployment = scope.deployments.find((item) => item.id === scope.depId) ?? null;
  const health = labels.health(deployment?.lastHealthStatus ?? "unknown");
  const applied = labels.release(deployment?.appliedReleaseId ? "converged" : null);

  const invalidate = () => {
    queryClient.invalidateQueries({ queryKey: ["gateway-environments"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-deployments"] });
    queryClient.invalidateQueries({ queryKey: ["overview"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-plugin-catalog"] });
    queryClient.invalidateQueries({ queryKey: ["gateway-plugin-schemas"] });
  };

  const remove = useMutation({
    mutationFn: (target: GatewayEnvironment) => environmentsApi.remove(target.id),
    onSuccess: () => {
      notify("success", t("gateway.environments.deleted"));
      setConfirm(null);
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const offline = useMutation({
    mutationFn: (id: string) => deploymentsApi.offline(id),
    onSuccess: () => {
      notify("success", t("gateway.environments.offlineDone"));
      setConfirm(null);
      invalidate();
      navigate(scope.envId ? `/gateway/environments?env=${scope.envId}` : "/gateway/environments");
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
            <div className="leaf-actions leaf-actions--wrap">
              <button type="button" className="btn" onClick={() => setRestoreOpen(true)}>
                {t("gateway.backup.restoreOpen")}
              </button>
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
            </div>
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
        <EnvironmentsListCard
          tab={tab}
          environments={scope.environments}
          deployments={scope.deployments}
          envId={scope.envId}
          depId={scope.depId}
          ariaLabel={t("gateway.environments.title")}
          onSelectEnv={scope.setEnv}
          onSelectDep={scope.setDep}
        />

        <EnvironmentsLeafPanel
          tab={tab}
          environment={environment}
          deployment={deployment}
          probe={deployment ? probes[deployment.id] : undefined}
          canWrite={canWrite}
          canOffline={canOffline}
          probing={Boolean(probe.isPending && deployment && probe.variables === deployment.id)}
          onEditEnv={() => environment && setEnvForm({ environment })}
          onDeleteEnv={() => environment && setConfirm({ kind: "environment", target: environment })}
          onEditDep={() => deployment && setDepForm({ deployment })}
          onRotateDep={() => deployment && setCredentialsFor(deployment.id)}
          onProbeDep={() => deployment && probe.mutate(deployment.id)}
          onCloneDep={() => deployment && setCloneSource(deployment)}
          onOfflineDep={() => deployment && setConfirm({ kind: "offline", target: deployment })}
          onSecurityDep={() => deployment && setSecurityFor(deployment)}
        />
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

      {securityFor ? (
        <DeploymentSecurityDialog
          deployment={securityFor}
          onClose={() => setSecurityFor(null)}
          onSaved={(saved) => {
            setSecurityFor(saved);
            invalidate();
          }}
        />
      ) : null}

      {restoreOpen ? (
        <RestoreDeploymentDialog
          environments={scope.environments}
          defaultEnvironmentId={scope.envId}
          onClose={() => {
            setRestoreOpen(false);
            invalidate();
          }}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={
            confirm.kind === "environment"
              ? t("gateway.environments.tabEnvironments")
              : t("gateway.environments.offline")
          }
          message={t(
            confirm.kind === "environment"
              ? "gateway.environments.deleteEnvConfirm"
              : "gateway.environments.offlineConfirm",
          )}
          confirmLabel={
            confirm.kind === "offline" ? t("gateway.environments.offline") : undefined
          }
          busy={confirm.kind === "offline" ? offline.isPending : remove.isPending}
          onConfirm={() =>
            confirm.kind === "offline"
              ? offline.mutate(confirm.target.id)
              : remove.mutate(confirm.target)
          }
          onClose={() => setConfirm(null)}
        />
      ) : null}
    </div>
  );
}

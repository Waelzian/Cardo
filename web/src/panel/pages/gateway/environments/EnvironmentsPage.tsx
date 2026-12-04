import { useMutation, useQueryClient } from "@tanstack/react-query";
import { useLayoutEffect, useRef, useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { deploymentsApi, environmentsApi, errorMessage } from "@/panel/api";
import type {
  DeploymentProbe,
  DeploymentSummary,
  GatewayEnvironment,
} from "@/shared/api/types";
import { useToast } from "@/shared/components/ui/Toast";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { useGatewayLabels } from "../shared/gatewayFormat";
import { DeploymentDetailView } from "./DeploymentDetailView";
import { RegistryFormDialog } from "../registry/RegistryFormDialog";
import { EnvironmentDetailView } from "./EnvironmentDetailView";
import { EnvironmentsPageDialogs, type EnvironmentConfirm } from "./EnvironmentsPageDialogs";
import { EnvironmentsListView } from "./EnvironmentsListView";
import "../../identity/shared/IdentityWorkspace.css";

type Tab = "environments" | "deployments";
type View = { kind: "list" } | { kind: "environment"; id: string } | { kind: "deployment"; id: string };

export function EnvironmentsPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const labels = useGatewayLabels();
  const [tab, setTab] = useState<Tab>("environments");
  const [view, setView] = useState<View>(() => {
    const dep = params.get("dep");
    return params.get("open") === "deployment" && dep
      ? { kind: "deployment", id: dep }
      : { kind: "list" };
  });
  const [envForm, setEnvForm] = useState<{ environment: GatewayEnvironment | null } | null>(null);
  const [depForm, setDepForm] = useState<{ deployment: DeploymentSummary | null } | null>(null);
  const [credentialsFor, setCredentialsFor] = useState<string | null>(null);
  const [cloneSource, setCloneSource] = useState<DeploymentSummary | null>(null);
  const [securityFor, setSecurityFor] = useState<DeploymentSummary | null>(null);
  const [registryFor, setRegistryFor] = useState<DeploymentSummary | null>(null);
  const [confirm, setConfirm] = useState<EnvironmentConfirm | null>(null);
  const [probes, setProbes] = useState<Record<string, DeploymentProbe>>({});
  const [restoreOpen, setRestoreOpen] = useState(false);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const canWrite = hasPermission(user, "gateway.write");
  const canOffline = canWrite && hasPermission(user, "gateway.publish");

  const environment = view.kind === "environment"
    ? scope.environments.find((item) => item.id === view.id) ?? null
    : null;
  const deployment = view.kind === "deployment"
    ? scope.deployments.find((item) => item.id === view.id) ?? null
    : null;
  const scopeDeployment = scope.deployments.find((item) => item.id === scope.depId) ?? null;
  const health = labels.health(scopeDeployment?.lastHealthStatus ?? "unknown");
  const applied = labels.release(scopeDeployment?.appliedReleaseId ? "converged" : null);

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
      move({ kind: "list" });
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const offline = useMutation({
    mutationFn: (id: string) => deploymentsApi.offline(id),
    onSuccess: () => {
      notify("success", t(confirm?.kind === "offline" && confirm.target.kind === "external"
        ? "gateway.environments.deregisterDone"
        : "gateway.environments.offlineDone"));
      setConfirm(null);
      move({ kind: "list" });
      invalidate();
      navigate(scope.envId ? `/gateway/environments?env=${scope.envId}` : "/gateway/environments");
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const probe = useMutation({
    mutationFn: (id: string) => deploymentsApi.probe(id),
    onSuccess: (result, id) => {
      setProbes((current) => ({ ...current, [id]: result }));
      notify("success", t("gateway.environments.probed", { status: labels.health(result.healthStatus).label }));
      invalidate();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  useLayoutEffect(() => {
    if (!moveFocus.current || !pane.current) return;
    moveFocus.current = false;
    const main = pane.current.closest("main");
    if (main) main.scrollTop = view.kind === "list" ? listScroll.current : 0;
    pane.current.focus({ preventScroll: true });
  }, [view]);

  function move(next: View) {
    const main = pane.current?.closest("main");
    if (view.kind === "list" && next.kind !== "list") listScroll.current = main?.scrollTop ?? 0;
    moveFocus.current = true;
    setView(next);
  }

  function openEnvironment(environmentId: string) {
    scope.setEnv(environmentId);
    move({ kind: "environment", id: environmentId });
  }

  function openDeployment(deploymentId: string) {
    scope.setDep(deploymentId);
    move({ kind: "deployment", id: deploymentId });
  }

  const totalDeployments = scope.environments.reduce((sum, item) => sum + item.deploymentCount, 0);
  const summary = [
    { label: t("gateway.environments.summary.environments"), value: scope.environments.length },
    { label: t("gateway.environments.summary.deployments"), value: totalDeployments },
    { label: t("gateway.environments.summary.health"), value: scopeDeployment ? health.label : "—" },
    { label: t("gateway.environments.summary.latest"), value: scopeDeployment ? applied.label : "—" },
  ];
  const tabs = [
    { key: "environments" as const, label: t("gateway.environments.tabEnvironments"), count: scope.environments.length },
    { key: "deployments" as const, label: t("gateway.environments.tabDeployments"), count: scope.deployments.length },
  ];

  return (
    <div className="identity-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "environment" && environment ? (
        <EnvironmentDetailView
          key={environment.id}
          environment={environment}
          canWrite={canWrite}
          onBack={() => move({ kind: "list" })}
          onEdit={() => setEnvForm({ environment })}
          onDelete={() => setConfirm({ kind: "environment", target: environment })}
        />
      ) : view.kind === "deployment" && deployment ? (
        <DeploymentDetailView
          key={deployment.id}
          deployment={deployment}
          probe={probes[deployment.id]}
          canWrite={canWrite}
          canOffline={canOffline}
          probing={Boolean(probe.isPending && probe.variables === deployment.id)}
          onBack={() => move({ kind: "list" })}
          onEdit={() => setDepForm({ deployment })}
          onRotate={() => setCredentialsFor(deployment.id)}
          onProbe={() => probe.mutate(deployment.id)}
          onClone={() => setCloneSource(deployment)}
          onOffline={() => setConfirm({ kind: "offline", target: deployment })}
          onSecurity={() => setSecurityFor(deployment)}
          onRegistry={() => setRegistryFor(deployment)}
        />
      ) : (
        <EnvironmentsListView
          canWrite={canWrite}
          summary={summary}
          tabs={tabs}
          tab={tab}
          onTab={setTab}
          loading={scope.loading}
          error={Boolean(scope.error)}
          environmentCount={scope.environments.length}
          environments={scope.environments}
          deployments={scope.deployments}
          onRestore={() => setRestoreOpen(true)}
          onNew={() => tab === "environments" || !scope.envId
            ? setEnvForm({ environment: null })
            : setDepForm({ deployment: null })}
          onOpenEnvironment={openEnvironment}
          onOpenDeployment={openDeployment}
        />
      )}

      <EnvironmentsPageDialogs
        envForm={envForm}
        onEnvironmentSaved={(saved) => {
          setEnvForm(null);
          scope.setEnv(saved.id);
          invalidate();
          setTab("environments");
          move({ kind: "environment", id: saved.id });
        }}
        onEnvironmentClose={() => setEnvForm(null)}
        depForm={depForm}
        environmentId={scope.envId}
        onDeploymentSaved={(saved) => {
          setDepForm(null);
          scope.setDep(saved.id);
          invalidate();
          setTab("deployments");
          move({ kind: "deployment", id: saved.id });
        }}
        onDeploymentClose={() => setDepForm(null)}
        credentialsFor={credentialsFor}
        onCredentialsSaved={() => {
          setCredentialsFor(null);
          invalidate();
        }}
        onCredentialsClose={() => setCredentialsFor(null)}
        cloneSource={cloneSource}
        deployments={scope.deployments}
        onCloned={() => {
          setCloneSource(null);
          invalidate();
        }}
        onCloneClose={() => setCloneSource(null)}
        securityFor={securityFor}
        onSecuritySaved={() => {
          setSecurityFor(null);
          invalidate();
        }}
        onSecurityClose={() => setSecurityFor(null)}
        restoreOpen={restoreOpen}
        environments={scope.environments}
        defaultEnvironmentId={scope.envId}
        onRestoreClose={() => {
          setRestoreOpen(false);
          invalidate();
        }}
        confirm={confirm}
        confirmBusy={confirm?.kind === "offline" ? offline.isPending : remove.isPending}
        onConfirm={() => {
          if (!confirm) return;
          if (confirm.kind === "offline") offline.mutate(confirm.target.id);
          else remove.mutate(confirm.target);
        }}
        onConfirmClose={() => setConfirm(null)}
      />

      {registryFor ? (
        <RegistryFormDialog
          entry={registryFor}
          onClose={() => setRegistryFor(null)}
          onSaved={() => {
            setRegistryFor(null);
            invalidate();
          }}
        />
      ) : null}
    </div>
  );
}

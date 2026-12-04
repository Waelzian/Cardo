import type {
  CloneResult,
  CredentialSummary,
  DeploymentSummary,
  GatewayEnvironment,
} from "@/shared/api/types";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { CloneDialog } from "./CloneDialog";
import { CredentialsDialog } from "./CredentialsDialog";
import { DeploymentFormDialog } from "./DeploymentFormDialog";
import { DeploymentSecurityDialog } from "./DeploymentSecurityDialog";
import { EnvironmentFormDialog } from "./EnvironmentFormDialog";
import { RestoreDeploymentDialog } from "./RestoreDeploymentDialog";

export type EnvironmentConfirm =
  | { kind: "environment"; target: GatewayEnvironment }
  | { kind: "offline"; target: DeploymentSummary };

export function EnvironmentsPageDialogs({
  envForm,
  onEnvironmentSaved,
  onEnvironmentClose,
  depForm,
  environmentId,
  onDeploymentSaved,
  onDeploymentClose,
  credentialsFor,
  onCredentialsSaved,
  onCredentialsClose,
  cloneSource,
  deployments,
  onCloned,
  onCloneClose,
  securityFor,
  onSecuritySaved,
  onSecurityClose,
  restoreOpen,
  environments,
  defaultEnvironmentId,
  onRestoreClose,
  confirm,
  confirmBusy,
  onConfirm,
  onConfirmClose,
}: {
  envForm: { environment: GatewayEnvironment | null } | null;
  onEnvironmentSaved: (environment: GatewayEnvironment) => void;
  onEnvironmentClose: () => void;
  depForm: { deployment: DeploymentSummary | null } | null;
  environmentId: string | null;
  onDeploymentSaved: (deployment: DeploymentSummary) => void;
  onDeploymentClose: () => void;
  credentialsFor: string | null;
  onCredentialsSaved: (summary: CredentialSummary) => void;
  onCredentialsClose: () => void;
  cloneSource: DeploymentSummary | null;
  deployments: DeploymentSummary[];
  onCloned: (result: CloneResult) => void;
  onCloneClose: () => void;
  securityFor: DeploymentSummary | null;
  onSecuritySaved: (deployment: DeploymentSummary) => void;
  onSecurityClose: () => void;
  restoreOpen: boolean;
  environments: GatewayEnvironment[];
  defaultEnvironmentId: string | null;
  onRestoreClose: () => void;
  confirm: EnvironmentConfirm | null;
  confirmBusy: boolean;
  onConfirm: () => void;
  onConfirmClose: () => void;
}) {
  const { t } = useI18n();

  return (
    <>
      {envForm ? (
        <EnvironmentFormDialog
          environment={envForm.environment}
          onClose={onEnvironmentClose}
          onSaved={onEnvironmentSaved}
        />
      ) : null}

      {depForm && environmentId ? (
        <DeploymentFormDialog
          environmentId={environmentId}
          deployment={depForm.deployment}
          onClose={onDeploymentClose}
          onSaved={onDeploymentSaved}
        />
      ) : null}

      {credentialsFor ? (
        <CredentialsDialog
          deploymentId={credentialsFor}
          onClose={onCredentialsClose}
          onSaved={onCredentialsSaved}
        />
      ) : null}

      {cloneSource ? (
        <CloneDialog
          source={cloneSource}
          deployments={deployments}
          onClose={onCloneClose}
          onCloned={onCloned}
        />
      ) : null}

      {securityFor ? (
        <DeploymentSecurityDialog
          deployment={securityFor}
          onClose={onSecurityClose}
          onSaved={onSecuritySaved}
        />
      ) : null}

      {restoreOpen ? (
        <RestoreDeploymentDialog
          environments={environments}
          defaultEnvironmentId={defaultEnvironmentId}
          onClose={onRestoreClose}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={confirm.kind === "environment"
            ? t("gateway.environments.tabEnvironments")
            : t(confirm.target.kind === "external"
              ? "gateway.environments.deregister"
              : "gateway.environments.offline")}
          message={t(confirm.kind === "environment"
            ? "gateway.environments.deleteEnvConfirm"
            : confirm.target.kind === "external"
              ? "gateway.environments.deregisterConfirm"
              : "gateway.environments.offlineConfirm")}
          confirmLabel={confirm.kind === "offline"
            ? t(confirm.target.kind === "external"
              ? "gateway.environments.deregister"
              : "gateway.environments.offline")
            : undefined}
          busy={confirmBusy}
          onConfirm={onConfirm}
          onClose={onConfirmClose}
        />
      ) : null}
    </>
  );
}

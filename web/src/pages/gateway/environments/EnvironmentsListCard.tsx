import type { DeploymentSummary, GatewayEnvironment } from "@/api/types";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { DeploymentsTable } from "./DeploymentsTable";
import { EnvironmentsTable } from "./EnvironmentsTable";

export function EnvironmentsListCard({
  tab,
  environments,
  deployments,
  envId,
  depId,
  ariaLabel,
  onSelectEnv,
  onSelectDep,
}: {
  tab: "environments" | "deployments";
  environments: GatewayEnvironment[];
  deployments: DeploymentSummary[];
  envId: string | null;
  depId: string | null;
  ariaLabel: string;
  onSelectEnv: (id: string) => void;
  onSelectDep: (id: string) => void;
}) {
  return (
    <section className="list-card" aria-label={ariaLabel}>
      {environments.length === 0 ? (
        <GatewayScopeEmpty needsDeployment={false} />
      ) : tab === "environments" ? (
        <EnvironmentsTable rows={environments} selectedId={envId} onSelect={onSelectEnv} />
      ) : (
        <DeploymentsTable rows={deployments} selectedId={depId} onSelect={onSelectDep} />
      )}
    </section>
  );
}

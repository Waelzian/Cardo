import { Plus } from "lucide-react";
import type { DeploymentSummary, GatewayEnvironment } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { DeploymentsTable } from "./DeploymentsTable";
import { EnvironmentsTable } from "./EnvironmentsTable";

export type EnvironmentsTab = "environments" | "deployments";

export function EnvironmentsListView({
  canWrite,
  summary,
  tabs,
  tab,
  onTab,
  loading,
  error,
  environmentCount,
  environments,
  deployments,
  onRestore,
  onNew,
  onOpenEnvironment,
  onOpenDeployment,
}: {
  canWrite: boolean;
  summary: { label: string; value: number | string }[];
  tabs: { key: EnvironmentsTab; label: string; count: number }[];
  tab: EnvironmentsTab;
  onTab: (tab: EnvironmentsTab) => void;
  loading: boolean;
  error: boolean;
  environmentCount: number;
  environments: GatewayEnvironment[];
  deployments: DeploymentSummary[];
  onRestore: () => void;
  onNew: () => void;
  onOpenEnvironment: (id: string) => void;
  onOpenDeployment: (id: string) => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <WorkspaceHeading
        title={t("gateway.environments.title")}
        description={t("gateway.environments.subtitle")}
        actions={canWrite && (
          <>
            <Button variant="quiet" onClick={onRestore}>{t("gateway.backup.restoreOpen")}</Button>
            <Button variant="primary" onClick={onNew}>
              <Plus size={17} aria-hidden="true" />
              {t(tab === "environments" ? "gateway.environments.newEnvironment" : "gateway.environments.newDeployment")}
            </Button>
          </>
        )}
      />
      <dl className="f-summary">
        {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
      </dl>
      <FocusTabs items={tabs} value={tab} onChange={onTab} ariaLabel={t("gateway.environments.title")} />

      {error && environmentCount === 0 ? (
        <div className="f-load-error" role="alert">
          <h2>{t("gateway.environments.loadError")}</h2>
          <p>{t("common.loadFailed")}</p>
        </div>
      ) : loading && environmentCount === 0 ? (
        <TableSkeleton label={t("common.loading")} columns={5} rows={5} />
      ) : tab === "environments" ? (
        <EnvironmentsTable rows={environments} onSelect={onOpenEnvironment} />
      ) : (
        <DeploymentsTable rows={deployments} onSelect={onOpenDeployment} />
      )}
    </>
  );
}

import { ArrowLeft } from "lucide-react";
import type { GatewayEnvironment } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function EnvironmentDetailView({ environment, canWrite, onBack, onEdit, onDelete }: {
  environment: GatewayEnvironment;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.environments.backToList")}
      </Button>
      <WorkspaceHeading
        title={environment.name}
        description={environment.description ?? undefined}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      <dl className="f-meta">
        <div><dt>{t("gateway.environments.deploymentCount")}</dt><dd>{environment.deploymentCount}</dd></div>
        <div><dt>{t("gateway.environments.sortOrder")}</dt><dd>{environment.sortOrder}</dd></div>
        <div><dt>{t("common.created")}</dt><dd>{formatDateTime(environment.createdAt, lang)}</dd></div>
        <div><dt>{t("common.updated")}</dt><dd>{formatDateTime(environment.updatedAt, lang)}</dd></div>
        <div><dt>{t("common.id")}</dt><dd className="mono">{environment.id}</dd></div>
      </dl>

      <WorkspaceSection title={t("gateway.environments.table.deployments")} description={t("gateway.environments.subtitle")}>
        <ul className="workspace-list">
          <li>
            <span>{t("gateway.environments.tabDeployments")}</span>
            <b>{environment.deploymentCount}</b>
          </li>
        </ul>
      </WorkspaceSection>
    </article>
  );
}

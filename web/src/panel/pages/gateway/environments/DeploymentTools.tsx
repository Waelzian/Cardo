import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/panel/api";
import { Button } from "@/shared/components/ui/Button";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ResourceBrowserDialog } from "./ResourceBrowserDialog";
import { UpgradeCheckDialog } from "./UpgradeCheckDialog";
import { DeclarativeDialog } from "./DeclarativeDialog";

/** Read-only tool entry points for one deployment. */
export function DeploymentTools({ deploymentId, canWrite }: {
  deploymentId: string;
  canWrite: boolean;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [resourcesOpen, setResourcesOpen] = useState(false);
  const [upgradeOpen, setUpgradeOpen] = useState(false);
  const [declarativeOpen, setDeclarativeOpen] = useState(false);

  const exportBackup = useMutation({
    mutationFn: () => deploymentsApi.exportBackup(deploymentId),
    onSuccess: (payload) => {
      const blob = new Blob([JSON.stringify(payload, null, 2)], { type: "application/json" });
      const url = URL.createObjectURL(blob);
      const anchor = window.document.createElement("a");
      anchor.href = url;
      anchor.download = `cardo-backup-${deploymentId.slice(0, 8)}.json`;
      anchor.click();
      URL.revokeObjectURL(url);
      notify("success", t("gateway.backup.exported"));
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  return (
    <>
      <div className="workspace-detail-actions">
        <Button size="small" variant="secondary" onClick={() => setResourcesOpen(true)}>
          {t("gateway.resources.open")}
        </Button>
        <Button size="small" variant="secondary" onClick={() => setUpgradeOpen(true)}>
          {t("gateway.upgrade.open")}
        </Button>
        <Button size="small" variant="secondary" onClick={() => setDeclarativeOpen(true)}>
          {t("gateway.declarative.open")}
        </Button>
        {canWrite ? (
          <Button size="small" variant="secondary" onClick={() => exportBackup.mutate()}
            busy={exportBackup.isPending}>
            {exportBackup.isPending ? t("gateway.backup.exporting") : t("gateway.backup.export")}
          </Button>
        ) : null}
      </div>

      {resourcesOpen ? (
        <ResourceBrowserDialog deploymentId={deploymentId} canWrite={canWrite}
          onClose={() => setResourcesOpen(false)} />
      ) : null}

      {upgradeOpen ? (
        <UpgradeCheckDialog deploymentId={deploymentId} onClose={() => setUpgradeOpen(false)} />
      ) : null}

      {declarativeOpen ? (
        <DeclarativeDialog deploymentId={deploymentId} canWrite={canWrite}
          onClose={() => setDeclarativeOpen(false)} />
      ) : null}
    </>
  );
}

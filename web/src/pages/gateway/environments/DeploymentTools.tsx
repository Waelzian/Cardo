import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { deploymentsApi, errorMessage } from "@/api";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import { ResourceBrowserDialog } from "./ResourceBrowserDialog";
import { UpgradeCheckDialog } from "./UpgradeCheckDialog";
import { DeclarativeDialog } from "./DeclarativeDialog";

/** 部署叶片的只读工具入口：资源浏览器、升级检查与配置备份导出。 */
export function DeploymentTools({
  deploymentId,
  canWrite,
}: {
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
      const blob = new Blob([JSON.stringify(payload, null, 2)], {
        type: "application/json",
      });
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
      <div className="leaf-actions leaf-actions--wrap">
        <button type="button" className="btn btn-small" onClick={() => setResourcesOpen(true)}>
          {t("gateway.resources.open")}
        </button>
        <button type="button" className="btn btn-small" onClick={() => setUpgradeOpen(true)}>
          {t("gateway.upgrade.open")}
        </button>
        <button type="button" className="btn btn-small" onClick={() => setDeclarativeOpen(true)}>
          {t("gateway.declarative.open")}
        </button>
        {canWrite ? (
          <button
            type="button"
            className="btn btn-small"
            onClick={() => exportBackup.mutate()}
            disabled={exportBackup.isPending}
          >
            {exportBackup.isPending ? t("gateway.backup.exporting") : t("gateway.backup.export")}
          </button>
        ) : null}
      </div>

      {resourcesOpen ? (
        <ResourceBrowserDialog
          deploymentId={deploymentId}
          canWrite={canWrite}
          onClose={() => setResourcesOpen(false)}
        />
      ) : null}

      {upgradeOpen ? (
        <UpgradeCheckDialog deploymentId={deploymentId} onClose={() => setUpgradeOpen(false)} />
      ) : null}

      {declarativeOpen ? (
        <DeclarativeDialog
          deploymentId={deploymentId}
          canWrite={canWrite}
          onClose={() => setDeclarativeOpen(false)}
        />
      ) : null}
    </>
  );
}

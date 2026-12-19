import type { ReactNode } from "react";
import type { Server } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { TabError } from "../ServerBits";
import { capabilityUnavailable } from "../serverCapabilities";
import { TransferHistoryPanel } from "./TransferHistoryPanel";

/** 文件页签统一门控：权限、节点状态、能力、开关、离线、根目录与加载失败都给出明确原因和动作。 */
export function ServerFilesGate({
  server,
  canFiles,
  canManage,
  filesCapable,
  offline,
  rootsCount,
  filesError,
  filesHasData,
  onRetry,
  onEditServer,
  children,
}: {
  server: Server;
  canFiles: boolean;
  canManage: boolean;
  filesCapable: boolean;
  offline: boolean;
  rootsCount: number;
  filesError: boolean;
  filesHasData: boolean;
  onRetry: () => void;
  onEditServer?: () => void;
  children: ReactNode;
}) {
  const { t } = useI18n();
  const settingsAction = canManage && onEditServer ? (
    <Button size="small" variant="secondary" onClick={onEditServer}>
      {t("servers.files.openSettings")}
    </Button>
  ) : undefined;

  if (!canFiles) {
    return <EmptyState title={t("servers.files.noPermission")} />;
  }

  if (server.status !== "active") {
    return <EmptyState title={t("servers.disabled")} description={t("servers.disabledHint")} />;
  }

  if (!filesCapable) {
    const reason = capabilityUnavailable(t, server, "files");
    return (
      <EmptyState
        title={reason.title}
        description={<>{reason.description} {t("servers.files.capabilityHint")}</>}
        action={settingsAction}
      />
    );
  }

  if (!server.filesEnabled) {
    return (
      <EmptyState
        title={t("servers.files.disabled")}
        description={<>{t("servers.files.disabledHint")} {t("servers.files.enableHint")}</>}
        action={settingsAction}
      />
    );
  }

  if (offline) {
    return (
      <EmptyState
        title={t("servers.files.agentOffline")}
        description={t("servers.files.agentOfflineHint")}
      />
    );
  }

  if (rootsCount === 0) {
    return (
      <EmptyState
        title={t("servers.files.rootsEmpty")}
        description={t("servers.files.capabilityHint")}
        action={settingsAction}
      />
    );
  }

  if (filesError && !filesHasData) {
    return (
      <>
        <TabError onRetry={onRetry} />
        <TransferHistoryPanel server={server} />
      </>
    );
  }

  return <>{children}</>;
}

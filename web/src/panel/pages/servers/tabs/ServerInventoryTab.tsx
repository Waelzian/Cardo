import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { RefreshCw } from "lucide-react";
import { errorMessage, serversApi } from "@/panel/api";
import type { Server } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { TabError, TabToolbar } from "../ServerBits";
import { ContainersSection } from "../inventory/ContainersSection";
import { ServicesSection } from "../inventory/ServicesSection";
import { isOnline } from "../serverFormat";

export function ServerInventoryTab({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canOperate = hasPermission(user, "servers.operate")
    && server.status === "active"
    && !server.readOnly;
  const canRefresh = hasPermission(user, "servers.operate")
    && server.status === "active"
    && isOnline(server);

  const inventory = useQuery({
    queryKey: ["server-inventory", server.id],
    queryFn: () => serversApi.inventory(server.id),
    refetchInterval: 15_000,
  });

  const refresh = useMutation({
    mutationFn: () => serversApi.refreshInventory(server.id),
    onSuccess: async () => {
      notify("success", t("servers.inventory.refreshed"));
      await queryClient.invalidateQueries({ queryKey: ["server-inventory", server.id] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (inventory.isError && !inventory.data) {
    return <TabError onRetry={() => { void inventory.refetch(); }} />;
  }

  const data = inventory.data;

  return (
    <>
      <TabToolbar>
        <Button size="small" variant="secondary" busy={refresh.isPending}
          disabled={!canRefresh}
          onClick={() => refresh.mutate()}>
          <RefreshCw size={15} aria-hidden="true" />{t("servers.inventory.refresh")}
        </Button>
        <span className="servers-toolbar-spacer" />
        <span className="servers-note">
          {t("servers.inventory.collectedAt")}: {formatDateTime(data?.collectedAt, lang)}
        </span>
      </TabToolbar>

      {data && !data.online ? (
        <p className="servers-note" role="status">{t("servers.inventory.offline")}</p>
      ) : null}
      {data?.error ? <p className="servers-note" role="status">{data.error}</p> : null}

      {inventory.isLoading ? (
        <TableSkeleton label={t("common.loading")} columns={4} />
      ) : !data ? (
        <EmptyState title={t("servers.inventory.noSnapshot")} />
      ) : (
        <>
          <WorkspaceSection title={t("servers.inventory.services")}>
            <ServicesSection
              server={server}
              services={data.services}
              canOperate={canOperate}
            />
          </WorkspaceSection>

          <WorkspaceSection title={t("servers.inventory.containers")}>
            <ContainersSection
              server={server}
              containers={data.containers}
              canOperate={canOperate}
            />
          </WorkspaceSection>
        </>
      )}
    </>
  );
}

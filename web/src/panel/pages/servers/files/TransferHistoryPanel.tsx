import { useInfiniteQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { Server, ServerFileTransfer } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { TabError, TransferStatusBadge } from "../ServerBits";
import { formatBytes, transferDirectionKey } from "../serverFormat";

export function TransferHistoryPanel({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canCleanup = hasPermission(user, "servers.write");
  const [pendingDelete, setPendingDelete] = useState<ServerFileTransfer | null>(null);

  const transfers = useInfiniteQuery({
    queryKey: ["server-transfers", server.id],
    queryFn: ({ pageParam }) => serversApi.files.transfers(server.id, 50, pageParam),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: (last) => last.nextCursor ?? undefined,
    refetchInterval: 15_000,
  });

  const remove = useMutation({
    mutationFn: (transferId: string) => serversApi.files.deleteTransfer(server.id, transferId),
    onSuccess: () => {
      notify("success", t("servers.files.transferDeleted"));
      setPendingDelete(null);
      queryClient.invalidateQueries({ queryKey: ["server-transfers", server.id] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (transfers.isError && !transfers.data) {
    return <TabError onRetry={() => { void transfers.refetch(); }} />;
  }

  const items = transfers.data?.pages.flatMap((page) => page.items) ?? [];

  const columns: ResourceColumn<ServerFileTransfer>[] = [
    {
      key: "started",
      label: t("servers.files.transferStartedAt"),
      rowHeader: true,
      cell: (row) => formatDateTime(row.startedAt, lang),
    },
    {
      key: "direction",
      label: t("servers.files.transferDirection"),
      cell: (row) => t(transferDirectionKey(row.direction)),
    },
    {
      key: "path",
      label: t("servers.files.transferPath"),
      cell: (row) => <span className="servers-mono">{row.path}</span>,
    },
    {
      key: "status",
      label: t("servers.files.transferStatus"),
      cell: (row) => <TransferStatusBadge status={row.status} />,
    },
    {
      key: "size",
      label: t("servers.files.transferSize"),
      cell: (row) => formatBytes(row.sizeBytes),
    },
    {
      key: "completed",
      label: t("servers.files.transferCompletedAt"),
      cell: (row) => (row.completedAt ? formatDateTime(row.completedAt, lang) : "—"),
    },
    {
      key: "actions",
      label: t("servers.actions"),
      cell: (row) => (canCleanup && isTerminalStatus(row.status) ? (
        <Button size="small" variant="danger" onClick={() => setPendingDelete(row)}>
          {t("common.delete")}
        </Button>
      ) : null),
    },
  ];

  return (
    <>
      <WorkspaceSection
        title={t("servers.files.transfersTitle")}
        description={t("servers.files.transfersHint")}
      >
        {items.length === 0 ? (
          <EmptyState title={t("servers.files.noTransfers")} />
        ) : (
          <>
            <ResourceTable
              caption={t("servers.files.transfersTitle")}
              rows={items}
              columns={columns}
              rowKey={(row) => row.id}
            />
            {transfers.hasNextPage ? (
              <div className="workspace-inline-actions">
                <Button
                  size="small"
                  variant="quiet"
                  disabled={transfers.isFetchingNextPage}
                  onClick={() => { void transfers.fetchNextPage(); }}
                >
                  {transfers.isFetchingNextPage ? t("common.loading") : t("servers.loadMore")}
                </Button>
              </div>
            ) : null}
          </>
        )}
      </WorkspaceSection>

      {pendingDelete ? (
        <ConfirmDialog
          title={t("servers.files.deleteTransferTitle")}
          message={`${t("servers.files.deleteTransferConfirm")} ${pendingDelete.path}`}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(pendingDelete.id)}
          onClose={() => setPendingDelete(null)}
        />
      ) : null}
    </>
  );
}

function isTerminalStatus(status: string): boolean {
  return status === "succeeded" || status === "failed";
}

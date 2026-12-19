import { useInfiniteQuery, useMutation, useQueryClient } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, serversApi } from "@/panel/api";
import type { Server, ServerCommandSummary } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState } from "@/shared/components/ui/Feedback";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { TabError } from "../ServerBits";
import { PROCESS_SIGNALS, SERVER_ACTIONS, actionKey } from "../serverFormat";
import { useServerCommand } from "../useServerCommand";
import { CommandDetailDialog } from "./CommandDetailDialog";
import { CommandHistoryTable } from "./CommandHistoryTable";
import { PendingCommandList } from "./PendingCommandList";
import { TemplateManager } from "./TemplateManager";
import { TemplatePicker } from "./TemplatePicker";

export function CommandPanel({ server }: { server: Server }) {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canCreate = hasPermission(user, "servers.operate") && server.status === "active";
  const canApprove = hasPermission(user, "servers.approve");
  const canCleanup = hasPermission(user, "servers.write");
  const canCancel = hasPermission(user, "servers.operate");
  const [action, setAction] = useState<string>(
    () => (server.readOnly ? "host.sync_inventory" : "service.restart"),
  );
  const [target, setTarget] = useState("");
  const [reason, setReason] = useState("");
  const [signal, setSignal] = useState<string>("SIGTERM");
  const [detailId, setDetailId] = useState<string | null>(null);
  const [pendingDelete, setPendingDelete] = useState<ServerCommandSummary | null>(null);
  const [templatesOpen, setTemplatesOpen] = useState(false);
  const command = useServerCommand(server.id);

  useEffect(() => {
    if (server.readOnly && action !== "host.sync_inventory") {
      setAction("host.sync_inventory");
    }
  }, [server.readOnly, action]);

  const commands = useInfiniteQuery({
    queryKey: ["server-commands", server.id],
    queryFn: ({ pageParam }) => serversApi.commands(server.id, 50, pageParam),
    initialPageParam: undefined as string | undefined,
    getNextPageParam: (last) => last.nextCursor ?? undefined,
    refetchInterval: 10_000,
  });

  const decide = useMutation({
    mutationFn: (input: { id: string; kind: "approve" | "reject"; reason?: string | null }) =>
      input.kind === "approve"
        ? serversApi.approveCommand(server.id, input.id)
        : serversApi.rejectCommand(server.id, input.id, input.reason ?? null),
    onSuccess: (_result, input) => {
      notify("success", t(input.kind === "approve" ? "servers.ops.approved" : "servers.ops.rejected"));
      queryClient.invalidateQueries({ queryKey: ["server-commands", server.id] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const cancelCommand = useMutation({
    mutationFn: (commandId: string) => serversApi.cancelCommand(server.id, commandId),
    onSuccess: () => {
      notify("success", t("servers.ops.commandCancelled"));
      queryClient.invalidateQueries({ queryKey: ["server-commands", server.id] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const remove = useMutation({
    mutationFn: (commandId: string) => serversApi.deleteCommand(server.id, commandId),
    onSuccess: () => {
      notify("success", t("servers.ops.commandDeleted"));
      setPendingDelete(null);
      setDetailId(null);
      queryClient.invalidateQueries({ queryKey: ["server-commands", server.id] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  if (commands.isError && !commands.data) {
    return <TabError onRetry={() => { void commands.refetch(); }} />;
  }

  const items = commands.data?.pages.flatMap((page) => page.items) ?? [];
  const pending = items.filter((item) => item.status === "pending_approval");
  const availableActions: readonly string[] = server.readOnly ? ["host.sync_inventory"] : SERVER_ACTIONS;
  const needsTarget = action !== "host.sync_inventory";

  return (
    <>
      {canCreate ? (
        <WorkspaceSection
          title={t("servers.ops.newCommand")}
          actions={(
            <Button size="small" variant="quiet" onClick={() => setTemplatesOpen(true)}>
              {t("servers.templates.open")}
            </Button>
          )}
        >
          <div className="f-form-grid">
            <div className="f-span-2">
              <TemplatePicker
                onApply={(template) => {
                  setAction(server.readOnly ? "host.sync_inventory" : template.action);
                  setTarget(template.defaultTarget ?? "");
                }}
              />
            </div>
            <FormField id="server-command-action" label={t("servers.ops.action")}>
              <Select value={action} onChange={(event) => setAction(event.target.value)}>
                {availableActions.map((item) => (
                  <option key={item} value={item}>{t(actionKey(item))}</option>
                ))}
              </Select>
            </FormField>
            <FormField id="server-command-target" label={t("servers.ops.target")}>
              <Input
                value={target}
                placeholder={t("servers.ops.targetPlaceholder")}
                onChange={(event) => setTarget(event.target.value)}
              />
            </FormField>
            {action === "process.signal" ? (
              <FormField id="server-command-signal" label={t("servers.processes.signal")}>
                <Select value={signal} onChange={(event) => setSignal(event.target.value)}>
                  {PROCESS_SIGNALS.map((item) => (
                    <option key={item} value={item}>{item}</option>
                  ))}
                </Select>
              </FormField>
            ) : null}
            <FormField id="server-command-reason" label={t("servers.ops.reason")} className="f-span-2">
              <Input
                value={reason}
                placeholder={t("servers.ops.reasonPlaceholder")}
                onChange={(event) => setReason(event.target.value)}
              />
            </FormField>
          </div>
          <div className="servers-command-submit">
            <Button
              variant="primary"
              busy={command.isPending}
              disabled={!target.trim() && needsTarget}
              onClick={() => command.mutate({
                action,
                target: target.trim() || "host",
                reason: reason.trim() || null,
                parametersJson: action === "process.signal"
                  ? JSON.stringify({ signal })
                  : null,
              }, {
                onSuccess: () => {
                  setTarget("");
                  setReason("");
                },
              })}
            >
              {t("servers.ops.newCommand")}
            </Button>
          </div>
        </WorkspaceSection>
      ) : null}

      <WorkspaceSection title={t("servers.ops.pending")}>
        {pending.length === 0 ? (
          <EmptyState title={t("servers.ops.noPending")} />
        ) : (
          <PendingCommandList
            items={pending}
            canApprove={canApprove}
            busy={decide.isPending}
            onApprove={(id) => decide.mutate({ id, kind: "approve" })}
            onReject={(id, rejectReason) => decide.mutate({ id, kind: "reject", reason: rejectReason })}
          />
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.ops.history")}>
        {items.length === 0 ? (
          <EmptyState title={t("servers.ops.noHistory")} />
        ) : (
          <>
            <CommandHistoryTable
              items={items}
              canCleanup={canCleanup}
              canCancel={canCancel}
              busy={cancelCommand.isPending}
              onDetail={setDetailId}
              onDelete={setPendingDelete}
              onCancel={(row) => cancelCommand.mutate(row.id)}
            />
            {commands.hasNextPage ? (
              <div className="workspace-inline-actions">
                <Button
                  size="small"
                  variant="quiet"
                  disabled={commands.isFetchingNextPage}
                  onClick={() => { void commands.fetchNextPage(); }}
                >
                  {commands.isFetchingNextPage ? t("common.loading") : t("servers.loadMore")}
                </Button>
              </div>
            ) : null}
          </>
        )}
      </WorkspaceSection>

      {detailId ? (
        <CommandDetailDialog
          serverId={server.id}
          commandId={detailId}
          onClose={() => setDetailId(null)}
        />
      ) : null}

      {templatesOpen && canCreate ? <TemplateManager onClose={() => setTemplatesOpen(false)} /> : null}

      {pendingDelete ? (
        <ConfirmDialog
          title={t("servers.ops.deleteCommandTitle")}
          message={`${t("servers.ops.deleteCommandConfirm")} ${t(actionKey(pendingDelete.action))} · ${pendingDelete.target}`}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(pendingDelete.id)}
          onClose={() => setPendingDelete(null)}
        />
      ) : null}
    </>
  );
}

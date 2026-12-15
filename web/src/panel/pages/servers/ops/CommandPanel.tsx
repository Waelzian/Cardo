import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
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
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { CommandStatusBadge, TabError } from "../ServerBits";
import { PROCESS_SIGNALS, SERVER_ACTIONS, actionKey } from "../serverFormat";
import { useServerCommand } from "../useServerCommand";
import { CommandDetailDialog } from "./CommandDetailDialog";
import { CommandHistoryTable } from "./CommandHistoryTable";
import { TemplateManager } from "./TemplateManager";
import { TemplatePicker } from "./TemplatePicker";

export function CommandPanel({ server }: { server: Server }) {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canOperate = hasPermission(user, "servers.operate") && !server.readOnly;
  const canApprove = hasPermission(user, "servers.approve");
  const canCleanup = hasPermission(user, "servers.write");
  const [action, setAction] = useState<string>("service.restart");
  const [target, setTarget] = useState("");
  const [reason, setReason] = useState("");
  const [signal, setSignal] = useState<string>("SIGTERM");
  const [detailId, setDetailId] = useState<string | null>(null);
  const [pendingDelete, setPendingDelete] = useState<ServerCommandSummary | null>(null);
  const [templatesOpen, setTemplatesOpen] = useState(false);
  const command = useServerCommand(server.id);

  const commands = useQuery({
    queryKey: ["server-commands", server.id],
    queryFn: () => serversApi.commands(server.id),
    refetchInterval: 10_000,
  });

  const decide = useMutation({
    mutationFn: (input: { id: string; kind: "approve" | "reject" }) => input.kind === "approve"
      ? serversApi.approveCommand(server.id, input.id)
      : serversApi.rejectCommand(server.id, input.id, null),
    onSuccess: (_result, input) => {
      notify("success", t(input.kind === "approve" ? "servers.ops.approved" : "servers.ops.rejected"));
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

  const items = commands.data?.items ?? [];
  const pending = items.filter((item) => item.status === "pending_approval");
  const needsTarget = action !== "host.sync_inventory";

  return (
    <>
      {canOperate ? (
        <WorkspaceSection
          title={t("servers.ops.newCommand")}
          actions={(
            <Button size="small" variant="quiet" onClick={() => setTemplatesOpen(true)}>
              {t("servers.templates.open")}
            </Button>
          )}
        >
          <div className="f-form-grid">
            <TemplatePicker
              onApply={(template) => {
                setAction(template.action);
                setTarget(template.defaultTarget ?? "");
              }}
            />
            <FormField id="server-command-action" label={t("servers.ops.action")}>
              <Select value={action} onChange={(event) => setAction(event.target.value)}>
                {SERVER_ACTIONS.map((item) => (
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
        </WorkspaceSection>
      ) : null}

      <WorkspaceSection title={t("servers.ops.pending")}>
        {pending.length === 0 ? (
          <EmptyState title={t("servers.ops.noPending")} />
        ) : (
          <ul className="servers-pending-list">
            {pending.map((row) => (
              <li key={row.id}>
                <div className="servers-pending-head">
                  <strong>{t(actionKey(row.action))} · <span className="servers-mono">{row.target}</span></strong>
                  <CommandStatusBadge status={row.status} />
                </div>
                <div className="servers-pending-meta">
                  {t("servers.ops.requestedBy")}: {row.requestedByName ?? "—"} ·{" "}
                  {formatDateTime(row.requestedAt, lang)}
                  {row.reason ? ` · ${row.reason}` : ""}
                </div>
                {canApprove ? (
                  <div className="workspace-inline-actions">
                    <Button size="small" variant="primary" busy={decide.isPending}
                      onClick={() => decide.mutate({ id: row.id, kind: "approve" })}>
                      {t("servers.ops.approve")}
                    </Button>
                    <Button size="small" variant="danger" busy={decide.isPending}
                      onClick={() => decide.mutate({ id: row.id, kind: "reject" })}>
                      {t("servers.ops.reject")}
                    </Button>
                  </div>
                ) : null}
              </li>
            ))}
          </ul>
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.ops.history")}>
        {items.length === 0 ? (
          <EmptyState title={t("servers.ops.noHistory")} />
        ) : (
          <CommandHistoryTable
            items={items}
            canCleanup={canCleanup}
            onDetail={setDetailId}
            onDelete={setPendingDelete}
          />
        )}
      </WorkspaceSection>

      {detailId ? (
        <CommandDetailDialog
          serverId={server.id}
          commandId={detailId}
          onClose={() => setDetailId(null)}
        />
      ) : null}

      {templatesOpen ? <TemplateManager onClose={() => setTemplatesOpen(false)} /> : null}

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

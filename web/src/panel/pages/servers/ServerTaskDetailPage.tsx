import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useRef, useState } from "react";
import { useNavigate, useParams } from "react-router-dom";
import { errorMessage, serversApi } from "@/panel/api";
import { createIdempotencyKey } from "@/panel/api/servers/shared";
import type { ServerTaskItem } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { CommandDetailDialog } from "./ops/CommandDetailDialog";
import { CommandStatusBadge } from "./ServerBits";
import { actionKey } from "./serverFormat";
import "../identity/shared/IdentityWorkspace.css";
import "./ServersWorkspace.css";

export function ServerTaskDetailPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { taskId = "" } = useParams();
  const [reason, setReason] = useState("");
  const [detail, setDetail] = useState<{ serverId: string; commandId: string } | null>(null);
  const [confirmCancel, setConfirmCancel] = useState(false);
  const retryKey = useRef<string | null>(null);

  const task = useQuery({
    queryKey: ["server-task", taskId],
    queryFn: () => serversApi.task(taskId),
    enabled: Boolean(taskId),
    refetchInterval: (query) => {
      const status = query.state.data?.task.status;
      return status === "running" || status === "pending_approval" ? 5_000 : false;
    },
  });

  const retry = useMutation({
    mutationFn: () => {
      retryKey.current ??= createIdempotencyKey();
      return serversApi.retryFailedTask(taskId, retryKey.current);
    },
    onSuccess: (result) => {
      retryKey.current = null;
      notify("success", t("servers.tasks.retried"));
      navigate(`/nodes/tasks/${result.task.id}`);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const cancel = useMutation({
    mutationFn: () => serversApi.cancelTask(taskId),
    onSuccess: () => {
      notify("success", t("servers.tasks.cancelled"));
      setConfirmCancel(false);
      queryClient.invalidateQueries({ queryKey: ["server-task", taskId] });
      queryClient.invalidateQueries({ queryKey: ["server-tasks"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const decide = useMutation({
    mutationFn: (kind: "approve" | "reject") => kind === "approve"
      ? serversApi.approveTask(taskId)
      : serversApi.rejectTask(taskId, reason.trim() || null),
    onSuccess: (_result, kind) => {
      notify("success", t(kind === "approve" ? "servers.tasks.approved" : "servers.tasks.rejected"));
      queryClient.invalidateQueries({ queryKey: ["server-task", taskId] });
      queryClient.invalidateQueries({ queryKey: ["server-tasks"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const row = task.data;
  const canApprove = hasPermission(user, "servers.approve");
  const canOperate = hasPermission(user, "servers.operate");

  if (task.isLoading) {
    return <FormSkeleton label={t("common.loading")} fields={4} columns={2} />;
  }

  if (task.isError || !row) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("common.loadFailed")}</h2>
        <p>{errorMessage(task.error)}</p>
        <Button size="small" onClick={() => { void task.refetch(); }}>{t("common.retry")}</Button>
      </div>
    );
  }

  const { task: summary, items } = row;
  const columns: ResourceColumn<ServerTaskItem>[] = [
    { key: "server", label: t("servers.table.name"), rowHeader: true, cell: (item) => item.serverName },
    { key: "status", label: t("servers.ops.status"), cell: (item) => <CommandStatusBadge status={item.status} /> },
    { key: "exit", label: t("servers.ops.exitCode"), cell: (item) => item.exitCode ?? "—" },
    { key: "started", label: t("servers.tasks.startedAt"),
      cell: (item) => item.startedAt ? formatDateTime(item.startedAt, lang) : "—" },
    { key: "completed", label: t("servers.ops.completedAt"),
      cell: (item) => item.completedAt ? formatDateTime(item.completedAt, lang) : "—" },
    { key: "reason", label: t("servers.ops.reason"),
      cell: (item) => <span className="servers-mono">{item.reason ?? "—"}</span> },
    { key: "actions", label: t("servers.actions"),
      cell: (item) => item.commandId ? (
        <Button
          size="small"
          variant="quiet"
          onClick={() => setDetail({ serverId: item.serverId, commandId: item.commandId! })}
        >
          {t("servers.ops.viewDetail")}
        </Button>
      ) : "—" },
  ];

  return (
    <div className="workspace-page servers-workspace">
      <WorkspaceHeading
        title={t("servers.tasks.detailTitle")}
        description={`${t(actionKey(summary.action))} · ${summary.target}`}
        actions={
          <>
            {canOperate && row.task.pendingApproval + row.task.queued + row.task.running > 0 ? (
              <Button variant="danger" busy={cancel.isPending} onClick={() => setConfirmCancel(true)}>
                {t("servers.tasks.cancel")}
              </Button>
            ) : null}
            {canOperate
              && row.task.failed > 0
              && row.task.running === 0
              && row.task.queued === 0
              && row.task.pendingApproval === 0 ? (
                <Button variant="secondary" busy={retry.isPending} onClick={() => retry.mutate()}>
                  {t("servers.tasks.retryFailed")}
                </Button>
              ) : null}
            <Button variant="quiet" onClick={() => navigate("/nodes/tasks")}>
              {t("servers.tasks.back")}
            </Button>
          </>
        }
      />

      <Summary
        name="server-task"
        items={[
          { label: t("servers.ops.status"), value: <CommandStatusBadge status={summary.status} /> },
          { label: t("servers.tasks.total"), value: summary.total },
          { label: t("servers.tasks.succeeded"), value: summary.succeeded },
          { label: t("servers.tasks.pending"), value: summary.failed + summary.rejected },
        ]}
      />

      {summary.pendingApproval > 0 && canApprove ? (
        <div className="f-inline-form">
          <FormField id="task-reject-reason" label={t("servers.ops.reason")}>
            <Input value={reason} onChange={(event) => setReason(event.target.value)} />
          </FormField>
          <Button
            variant="primary"
            busy={decide.isPending}
            onClick={() => decide.mutate("approve")}
          >
            {t("servers.tasks.approveAll", { count: summary.pendingApproval })}
          </Button>
          <Button
            variant="danger"
            busy={decide.isPending}
            onClick={() => decide.mutate("reject")}
          >
            {t("servers.tasks.rejectAll", { count: summary.pendingApproval })}
          </Button>
        </div>
      ) : null}

      <section aria-label={t("servers.tasks.detailTitle")}>
        <ResourceTable
          caption={t("servers.tasks.detailTitle")}
          rows={items}
          columns={columns}
          rowKey={(item) => item.commandId ?? item.serverId}
        />
      </section>

      {detail ? (
        <CommandDetailDialog
          serverId={detail.serverId}
          commandId={detail.commandId}
          onClose={() => setDetail(null)}
        />
      ) : null}

      {confirmCancel ? (
        <ConfirmDialog
          title={t("servers.tasks.cancelTitle")}
          message={t("servers.tasks.cancelConfirm")}
          busy={cancel.isPending}
          onConfirm={() => cancel.mutate()}
          onClose={() => setConfirmCancel(false)}
        />
      ) : null}
    </div>
  );
}

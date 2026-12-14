import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useNavigate, useParams } from "react-router-dom";
import { errorMessage, serversApi } from "@/panel/api";
import type { AgentUpdateTarget } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Summary } from "@/shared/components/layout/Summary";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";

export function AgentUpdateJobPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const { jobId = "" } = useParams();
  const job = useQuery({
    queryKey: ["agent-update-job", jobId],
    queryFn: () => serversApi.agentUpdateJob(jobId),
    enabled: Boolean(jobId),
    refetchInterval: (query) => query.state.data?.status === "running" ? 5_000 : false,
  });

  const resume = useMutation({
    mutationFn: () => serversApi.resumeAgentUpdateJob(jobId),
    onSuccess: () => {
      notify("success", t("servers.updates.resumed"));
      void queryClient.invalidateQueries({ queryKey: ["agent-update-job", jobId] });
      void queryClient.invalidateQueries({ queryKey: ["agent-update-jobs"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const row = job.data;
  const canResume = hasPermission(user, "servers.write");
  if (job.isLoading) {
    return <p className="f-muted">{t("common.loading")}</p>;
  }

  if (job.isError || !row) {
    return (
      <div className="f-load-error" role="alert">
        <h2>{t("common.loadFailed")}</h2>
        <p>{errorMessage(job.error)}</p>
        <Button size="small" onClick={() => { void job.refetch(); }}>{t("common.retry")}</Button>
      </div>
    );
  }

  const columns: ResourceColumn<AgentUpdateTarget>[] = [
    { key: "server", label: t("servers.table.name"), rowHeader: true, cell: (item) => item.serverName },
    { key: "stage", label: t("servers.updates.stage"), cell: (item) => item.stage },
    { key: "status", label: t("servers.ops.status"),
      cell: (item) => <StatusBadge tone={targetTone(item.status)}>{t(targetKey(item.status))}</StatusBadge> },
    { key: "started", label: t("servers.tasks.startedAt"),
      cell: (item) => item.startedAt ? formatDateTime(item.startedAt, lang) : "—" },
    { key: "completed", label: t("servers.ops.completedAt"),
      cell: (item) => item.completedAt ? formatDateTime(item.completedAt, lang) : "—" },
    { key: "error", label: t("servers.updates.error"), cell: (item) => item.error ?? "—" },
  ];

  return (
    <div className="workspace-page servers-workspace">
      <WorkspaceHeading
        title={t("servers.updates.jobTitle")}
        description={`${row.version} · ${row.platform}/${row.arch} · ${row.scopeValue ?? t("servers.updates.scopeAll")}`}
        actions={
          <>
            {row.status === "paused" && canResume ? (
              <Button variant="primary" busy={resume.isPending} onClick={() => resume.mutate()}>
                {t("servers.updates.resume")}
              </Button>
            ) : null}
            <Button variant="quiet" onClick={() => navigate("/nodes/agent-updates")}>
              {t("servers.tasks.back")}
            </Button>
          </>
        }
      />

      <Summary
        name="agent-update-job"
        items={[
          { label: t("servers.ops.status"), value: <StatusBadge tone={jobTone(row.status)}>{t(jobKey(row.status))}</StatusBadge> },
          { label: t("servers.updates.stage"), value: row.stage },
          { label: t("servers.tasks.total"), value: row.targets.length },
          { label: t("servers.tasks.succeeded"), value: row.targets.filter((x) => x.status === "succeeded").length },
        ]}
      />

      <ResourceTable
        caption={t("servers.updates.jobTitle")}
        rows={row.targets}
        columns={columns}
        rowKey={(item) => item.serverId}
      />
    </div>
  );
}

function targetTone(status: string): "neutral" | "success" | "warning" | "danger" | "info" {
  switch (status) {
    case "succeeded": return "success";
    case "running": return "info";
    case "failed": return "danger";
    case "skipped": return "neutral";
    default: return "neutral";
  }
}

function targetKey(status: string): "servers.updates.target.pending" | "servers.updates.target.running"
  | "servers.updates.target.succeeded" | "servers.updates.target.failed" | "servers.updates.target.skipped" {
  switch (status) {
    case "running": return "servers.updates.target.running";
    case "succeeded": return "servers.updates.target.succeeded";
    case "failed": return "servers.updates.target.failed";
    case "skipped": return "servers.updates.target.skipped";
    default: return "servers.updates.target.pending";
  }
}

function jobTone(status: string): "neutral" | "success" | "warning" | "danger" | "info" {
  switch (status) {
    case "running": return "info";
    case "paused": return "warning";
    case "completed": return "success";
    default: return "danger";
  }
}

function jobKey(status: string): "servers.updates.status.running" | "servers.updates.status.paused"
  | "servers.updates.status.completed" | "servers.updates.status.failed" {
  switch (status) {
    case "running": return "servers.updates.status.running";
    case "paused": return "servers.updates.status.paused";
    case "completed": return "servers.updates.status.completed";
    default: return "servers.updates.status.failed";
  }
}

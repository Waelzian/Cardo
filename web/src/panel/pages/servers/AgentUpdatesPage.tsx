import { keepPreviousData, useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate } from "react-router-dom";
import { errorMessage, serversApi } from "@/panel/api";
import type { AgentRelease, AgentUpdateJob } from "@/shared/api/types";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, StatusBadge, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatBytes } from "./serverFormat";
import { formatDateTime } from "@/shared/lib/format";
import { hasPermission } from "@/shared/lib/permissions";
import { AgentReleaseUploadDialog } from "./AgentReleaseUploadDialog";
import { AgentUpdatePushDialog } from "./AgentUpdatePushDialog";
import { updateStageLabel } from "./AgentUpdateJobPage";
import "../identity/shared/IdentityWorkspace.css";
import "./ServersWorkspace.css";

export function AgentUpdatesPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "servers.write");
  const [uploadOpen, setUploadOpen] = useState(false);
  const [push, setPush] = useState<AgentRelease | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<AgentRelease | null>(null);

  const releases = useQuery({ queryKey: ["agent-releases"], queryFn: serversApi.agentReleases });
  const jobs = useQuery({
    queryKey: ["agent-update-jobs"],
    queryFn: () => serversApi.agentUpdateJobs(50),
    placeholderData: keepPreviousData,
    refetchInterval: 10_000,
    refetchIntervalInBackground: false,
  });
  const servers = useQuery({ queryKey: ["servers-list"], queryFn: () => serversApi.listAll() });

  const remove = useMutation({
    mutationFn: (id: string) => serversApi.deleteAgentRelease(id),
    onSuccess: () => {
      notify("success", t("servers.updates.releaseDeleted"));
      setDeleteTarget(null);
      queryClient.invalidateQueries({ queryKey: ["agent-releases"] });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const releaseRows = releases.data ?? [];
  const jobRows = jobs.data?.items ?? [];

  if (!releases.data && releases.isLoading) {
    return (
      <div className="workspace-page servers-workspace">
        <TableSkeleton label={t("common.loading")} columns={6} />
      </div>
    );
  }

  const releaseColumns: ResourceColumn<AgentRelease>[] = [
    { key: "version", label: t("servers.updates.version"), rowHeader: true, cell: (row) => row.version },
    { key: "platform", label: t("servers.updates.platform"), cell: (row) => `${row.platform}/${row.arch}` },
    { key: "size", label: t("servers.files.size"), cell: (row) => formatBytes(row.sizeBytes) },
    { key: "sha", label: "SHA-256", cell: (row) => <span className="servers-mono">{row.sha256.slice(0, 16)}…</span> },
    { key: "created", label: t("servers.updates.createdAt"), cell: (row) => formatDateTime(row.createdAt, lang) },
    { key: "actions", label: t("servers.actions"), cell: (row) => (
      <div className="workspace-inline-actions">
        {canWrite ? (
          <>
            <Button size="small" variant="primary" onClick={() => setPush(row)}>{t("servers.updates.push")}</Button>
            <Button size="small" variant="danger" onClick={() => setDeleteTarget(row)}>{t("common.delete")}</Button>
          </>
        ) : "—"}
      </div>
    ) },
  ];

  const jobColumns: ResourceColumn<AgentUpdateJob>[] = [
    { key: "created", label: t("servers.updates.createdAt"), rowHeader: true,
      cell: (row) => formatDateTime(row.createdAt, lang) },
    { key: "version", label: t("servers.updates.version"), cell: (row) => row.version },
    { key: "scope", label: t("servers.updates.scope"), cell: (row) => row.scopeValue ?? t("servers.updates.scopeAll") },
    { key: "status", label: t("servers.ops.status"),
      cell: (row) => <StatusBadge tone={jobTone(row.status)}>{t(jobKey(row.status))}</StatusBadge> },
    { key: "stage", label: t("servers.updates.stage"), cell: (row) => updateStageLabel(row.stage, lang) },
    { key: "progress", label: t("servers.tasks.result"),
      cell: (row) => `${row.targets.filter((x) => x.status === "succeeded" || x.status === "skipped").length}/${row.targets.length}` },
    { key: "actions", label: t("servers.actions"),
      cell: (row) => <Button size="small" variant="quiet" onClick={() => navigate(`/nodes/agent-updates/${row.id}`)}>{t("servers.tasks.open")}</Button> },
  ];

  return (
    <div className="workspace-page servers-workspace">
      <WorkspaceHeading
        title={t("servers.updates.title")}
        description={t("servers.updates.subtitle")}
        actions={
          canWrite ? <Button variant="primary" onClick={() => setUploadOpen(true)}>{t("servers.updates.upload")}</Button> : null
        }
      />

      <WorkspaceSection title={t("servers.updates.releases")}>
        {releaseRows.length === 0 ? (
          <EmptyState plain title={t("servers.updates.noReleases")} description={t("servers.updates.noReleasesHint")} />
        ) : (
          <ResourceTable caption={t("servers.updates.releases")} rows={releaseRows} columns={releaseColumns} rowKey={(row) => row.id} />
        )}
      </WorkspaceSection>

      <WorkspaceSection title={t("servers.updates.jobs")}>
        {jobRows.length === 0 ? (
          <EmptyState plain title={t("servers.updates.noJobs")} />
        ) : (
          <ResourceTable caption={t("servers.updates.jobs")} rows={jobRows} columns={jobColumns} rowKey={(row) => row.id} />
        )}
      </WorkspaceSection>

      {uploadOpen ? (
        <AgentReleaseUploadDialog
          onClose={() => setUploadOpen(false)}
          onUploaded={(release) => {
            setUploadOpen(false);
            notify("success", t("servers.updates.releaseUploaded"));
            queryClient.invalidateQueries({ queryKey: ["agent-releases"] });
            void release;
          }}
        />
      ) : null}

      {push ? (
        <AgentUpdatePushDialog
          release={push}
          servers={servers.data ?? []}
          onClose={() => setPush(null)}
          onCreated={(jobId) => {
            setPush(null);
            queryClient.invalidateQueries({ queryKey: ["agent-update-jobs"] });
            navigate(`/nodes/agent-updates/${jobId}`);
          }}
        />
      ) : null}

      {deleteTarget ? (
        <ConfirmDialog
          title={t("servers.updates.deleteTitle")}
          message={`${deleteTarget.version} · ${deleteTarget.platform}/${deleteTarget.arch}`}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(deleteTarget.id)}
          onClose={() => setDeleteTarget(null)}
        />
      ) : null}
    </div>
  );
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

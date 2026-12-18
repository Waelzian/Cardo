import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import {
  errorMessage,
  workspacesApi,
  type EnvironmentSummary,
  type ProjectSummary,
} from "@/panel/api";
import { useEnvironmentScope } from "@/panel/hooks/environmentScope";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { ResourceTable } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { EmptyState, TableSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { EnvironmentFormDialog } from "./EnvironmentFormDialog";
import { EnvironmentMembersDialog } from "./EnvironmentMembersDialog";
import { ProjectFormDialog } from "./ProjectFormDialog";
import { buildEnvironmentColumns, buildProjectColumns } from "./workspaceColumns";
import "../identity/shared/IdentityWorkspace.css";

export function EnvironmentsPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const { isPlatformAdmin, environments: accessibleEnvs, canManageAny } = useEnvironmentScope();
  const [selectedProjectId, setSelectedProjectId] = useState<string | null>(null);
  const [projectDialog, setProjectDialog] = useState<{ project: ProjectSummary | null } | null>(null);
  const [envDialog, setEnvDialog] = useState<{ projectId: string; env: EnvironmentSummary | null } | null>(null);
  const [membersTarget, setMembersTarget] = useState<EnvironmentSummary | null>(null);
  const [deleteProject, setDeleteProject] = useState<ProjectSummary | null>(null);
  const [deleteEnv, setDeleteEnv] = useState<EnvironmentSummary | null>(null);

  const projectsQuery = useQuery({
    queryKey: ["workspaces", "projects"],
    queryFn: workspacesApi.listProjects,
    enabled: isPlatformAdmin,
  });

  const projects = projectsQuery.data ?? [];
  const activeProjectId = selectedProjectId ?? projects[0]?.id ?? null;

  const projectEnvsQuery = useQuery({
    queryKey: ["workspaces", "project-environments", activeProjectId],
    queryFn: () => workspacesApi.listEnvironments(activeProjectId!),
    enabled: isPlatformAdmin && Boolean(activeProjectId),
  });

  const refreshAll = () => {
    void queryClient.invalidateQueries({ queryKey: ["workspaces"] });
    void queryClient.invalidateQueries({ queryKey: ["environments", "accessible"] });
  };

  const removeProject = useMutation({
    mutationFn: (id: string) => workspacesApi.deleteProject(id),
    onSuccess: () => {
      notify("success", t("workspaces.projectDeleted"));
      setDeleteProject(null);
      setSelectedProjectId(null);
      refreshAll();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const removeEnv = useMutation({
    mutationFn: (id: string) => workspacesApi.deleteEnvironment(id),
    onSuccess: () => {
      notify("success", t("workspaces.envDeleted"));
      setDeleteEnv(null);
      refreshAll();
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const manageableEnvs = isPlatformAdmin
    ? (projectEnvsQuery.data ?? [])
    : accessibleEnvs.filter((env) => env.effectiveRole === "admin");

  const projectColumns = buildProjectColumns(
    t,
    activeProjectId,
    setSelectedProjectId,
    (project) => setProjectDialog({ project }),
    setDeleteProject,
  );

  const envColumns = buildEnvironmentColumns(
    t,
    isPlatformAdmin,
    setMembersTarget,
    (env) => setEnvDialog({ projectId: env.projectId, env }),
    setDeleteEnv,
  );

  return (
    <div className="workspace-page">
      <WorkspaceHeading title={t("workspaces.title")} description={t("workspaces.subtitle")} />

      {!canManageAny ? (
        <EmptyState title={t("workspaces.title")} description={t("workspaces.noManageAccess")} />
      ) : null}

      {isPlatformAdmin ? (
        <WorkspaceSection
          title={t("workspaces.projectsTitle")}
          description={t("workspaces.projectsSubtitle")}
          actions={
            <Button size="small" variant="primary" onClick={() => setProjectDialog({ project: null })}>
              {t("workspaces.newProject")}
            </Button>
          }
        >
          {projectsQuery.isLoading
            ? <TableSkeleton label={t("common.loading")} rows={3} />
            : (
              <ResourceTable
                caption={t("workspaces.projectsTitle")}
                rows={projects}
                rowKey={(row) => row.id}
                columns={projectColumns}
              />
            )}
        </WorkspaceSection>
      ) : null}

      {canManageAny ? (
        <WorkspaceSection
          title={t("workspaces.envsTitle")}
          description={t(isPlatformAdmin ? "workspaces.envsSubtitle" : "workspaces.nonAdminNotice")}
          actions={
            isPlatformAdmin && activeProjectId ? (
              <Button size="small" variant="primary" onClick={() => setEnvDialog({ projectId: activeProjectId, env: null })}>
                {t("workspaces.newEnv")}
              </Button>
            ) : undefined
          }
        >
          {isPlatformAdmin && projectEnvsQuery.isLoading
            ? <TableSkeleton label={t("common.loading")} rows={3} />
            : (
              <ResourceTable
                caption={t("workspaces.envsTitle")}
                rows={manageableEnvs}
                rowKey={(row) => row.id}
                columns={envColumns}
              />
            )}
        </WorkspaceSection>
      ) : null}

      {projectDialog ? (
        <ProjectFormDialog
          project={projectDialog.project}
          onClose={() => setProjectDialog(null)}
          onSaved={() => { setProjectDialog(null); refreshAll(); }}
        />
      ) : null}
      {envDialog ? (
        <EnvironmentFormDialog
          projectId={envDialog.projectId}
          environment={envDialog.env}
          onClose={() => setEnvDialog(null)}
          onSaved={() => { setEnvDialog(null); refreshAll(); }}
        />
      ) : null}
      {membersTarget ? (
        <EnvironmentMembersDialog environment={membersTarget} onClose={() => setMembersTarget(null)} />
      ) : null}
      {deleteProject ? (
        <ConfirmDialog
          title={t("workspaces.deleteProjectTitle")}
          message={t("workspaces.deleteProjectConfirm", { name: deleteProject.name })}
          confirmLabel={t("common.delete")}
          busy={removeProject.isPending}
          onClose={() => setDeleteProject(null)}
          onConfirm={() => removeProject.mutate(deleteProject.id)}
        />
      ) : null}
      {deleteEnv ? (
        <ConfirmDialog
          title={t("workspaces.deleteEnvTitle")}
          message={t("workspaces.deleteEnvConfirm", { name: deleteEnv.name })}
          confirmLabel={t("common.delete")}
          busy={removeEnv.isPending}
          onClose={() => setDeleteEnv(null)}
          onConfirm={() => removeEnv.mutate(deleteEnv.id)}
        />
      ) : null}
    </div>
  );
}

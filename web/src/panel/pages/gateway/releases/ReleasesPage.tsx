import { useState } from "react";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useEnvironmentScope } from "@/panel/hooks/environmentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { SummarySkeleton } from "@/shared/components/ui/Feedback";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { ReleaseDetailView } from "./ReleaseDetailView";
import { ReleasesChangeset } from "./ReleasesChangeset";
import { ReleasesHistory } from "./ReleasesHistory";
import { useReleases, type ReleasesTab } from "./useReleases";
import "../../identity/shared/IdentityWorkspace.css";

type View = { kind: "list" } | { kind: "detail"; id: string };

export function ReleasesPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const envScope = useEnvironmentScope();
  const [tab, setTab] = useState<ReleasesTab>("changes");
  const [view, setView] = useState<View>({ kind: "list" });
  const [page, setPage] = useState(1);
  const selectedId = view.kind === "detail" ? view.id : null;
  const releases = useReleases(scope.depId, tab, page, selectedId);
  const deployment = scope.deployments.find((item) => item.id === scope.depId) ?? null;
  const canPublish = hasPermission(user, "gateway.write") && hasPermission(user, "gateway.publish");
  const external = deployment?.kind === "external";

  if (!scope.depId) {
    return (
      <div className="workspace-page">
        <WorkspaceHeading title={t("gateway.releases.title")} description={t("gateway.releases.subtitle")} />
        {scope.loading
          ? <SummarySkeleton label={t("common.loading")} cells={2} />
          : <GatewayScopeEmpty />}
      </div>
    );
  }

  function changeTab(next: ReleasesTab) {
    setTab(next);
    setView({ kind: "list" });
    setPage(1);
  }

  if (view.kind === "detail") {
    return (
      <div className="workspace-page">
        <ReleaseDetailView
          detail={releases.detail.data}
          loading={releases.detail.isLoading}
          error={releases.detail.error}
          canPublish={canPublish}
          appliedReleaseId={deployment?.appliedReleaseId ?? null}
          busy={{
            rollback: releases.rollback.isPending,
            retry: releases.retry.isPending,
            cancel: releases.cancel.isPending,
            finalize: releases.finalize.isPending,
          }}
          onRollback={(note) => releases.rollback.mutate({ releaseId: view.id, note })}
          onRetry={(note) => releases.retry.mutate({ releaseId: view.id, note })}
          onCancel={() => releases.cancel.mutate(view.id)}
          onFinalize={() => releases.finalize.mutate(view.id)}
          onReload={() => { void releases.detail.refetch(); }}
          onBack={() => setView({ kind: "list" })}
        />
      </div>
    );
  }

  const tabs = [
    { key: "changes" as const, label: t("gateway.releases.tab.changes"), count: releases.changeset.data?.changeCount },
    { key: "history" as const, label: t("gateway.releases.tab.history"), count: releases.history.data?.total },
  ];

  return (
    <div className="workspace-page">
      <WorkspaceHeading title={t("gateway.releases.title")} description={t("gateway.releases.subtitle")} />
      {envScope.current ? (
        <p className="f-notice" role="note">
          {t("gateway.scope.banner", { project: envScope.current.projectName, env: envScope.current.name })}
        </p>
      ) : null}
      {external ? <p className="f-notice" role="note">{t("gateway.releases.externalNotice")}</p> : null}
      <FocusTabs items={tabs} value={tab} onChange={changeTab} ariaLabel={t("gateway.releases.title")} />

      {tab === "changes" ? (
        <ReleasesChangeset
          depId={scope.depId}
          changeset={releases.changeset.data}
          loading={releases.changeset.isLoading}
          error={releases.changeset.error}
          canPublish={canPublish}
          publishing={releases.publish.isPending}
          onPublish={(note) => {
            releases.publish.mutate(note);
            changeTab("history");
          }}
          onReload={() => { void releases.changeset.refetch(); }}
        />
      ) : (
        <ReleasesHistory
          rows={releases.history.data?.items ?? []}
          total={releases.history.data?.total ?? 0}
          page={page}
          loading={releases.history.isLoading}
          error={releases.history.error}
          onPage={setPage}
          onSelect={(id) => setView({ kind: "detail", id })}
          onReload={() => { void releases.history.refetch(); }}
        />
      )}
    </div>
  );
}

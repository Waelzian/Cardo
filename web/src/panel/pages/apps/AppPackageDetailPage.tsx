import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { useMemo, useState } from "react";
import { Link, useNavigate, useParams, useSearchParams } from "react-router-dom";
import { appsApi, errorMessage } from "@/panel/api";
import type { AppManifestView, AppPackageVersionSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { LoadError } from "@/shared/components/ui/LoadError";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { formatDateTime } from "@/shared/lib/format";
import { appCategory, appIcon, categoryKey } from "./appMeta";
import { AppBlueprint } from "./blueprint/AppBlueprint";
import { ManifestSource } from "./blueprint/ManifestSource";
import "../identity/shared/IdentityWorkspace.css";
import "./AppStoreWorkspace.css";

export function AppPackageDetailPage() {
  const { id } = useParams();
  const [searchParams] = useSearchParams();
  const nodeId = searchParams.get("nodeId");
  const deployQuery = nodeId ? `?nodeId=${encodeURIComponent(nodeId)}` : "";
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const detail = useQuery({
    queryKey: ["app-package", id],
    queryFn: () => appsApi.packages.get(id!),
    enabled: Boolean(id),
  });
  const [confirming, setConfirming] = useState(false);

  const parsed = useMemo<AppManifestView | null>(() => {
    if (!detail.data) {
      return null;
    }

    try {
      return JSON.parse(detail.data.manifest) as AppManifestView;
    } catch {
      return null;
    }
  }, [detail.data]);

  const source = useMemo(() => {
    if (!detail.data) {
      return "";
    }

    try {
      return JSON.stringify(JSON.parse(detail.data.manifest), null, 2);
    } catch {
      return detail.data.manifest;
    }
  }, [detail.data]);

  const remove = useMutation({
    mutationFn: () => appsApi.packages.remove(id!),
    onSuccess: () => {
      notify("success", t("apps.detail.delete"));
      queryClient.invalidateQueries({ queryKey: ["app-packages"] });
      queryClient.invalidateQueries({ queryKey: ["app-store-summary"] });
      navigate("/apps/store");
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  if (detail.isLoading) return <div className="workspace-page"><DetailSkeleton label={t("common.loading")} /></div>;

  // 加载失败时给出可重试的错误板，而不是留一片空白画布。
  if (!detail.data) {
    return (
      <div className="workspace-page apps-workspace">
        <Link className="apps-back" to="/apps/store">
          <ArrowLeft size={16} aria-hidden="true" /> {t("apps.detail.back")}
        </Link>
        <LoadError
          title={t("apps.detail.loadError")}
          message={errorMessage(detail.error)}
          onRetry={() => { void detail.refetch(); }}
        />
      </div>
    );
  }

  const { summary, versions } = detail.data;
  const canWrite = hasPermission(user, "apps.write");
  const canDeploy = hasPermission(user, "apps.deploy");
  const category = appCategory(summary.slug, summary.name);

  const columns: ResourceColumn<AppPackageVersionSummary>[] = [
    {
      key: "version",
      label: t("apps.table.version"),
      rowHeader: true,
      cell: (row) => <span className="mono">{row.version}</span>,
    },
    {
      key: "published",
      label: t("apps.table.updated"),
      cell: (row) => <span className="mono">{formatDateTime(row.publishedAt, lang)}</span>,
    },
    {
      key: "by",
      label: t("apps.deployments.detail.requestedBy"),
      cell: (row) => row.publishedByName ?? "—",
    },
    {
      key: "notes",
      label: t("apps.publish.releaseNotes"),
      cell: (row) => row.releaseNotes ?? "—",
    },
    {
      key: "sha",
      label: t("apps.detail.signature"),
      cell: (row) => <span className="mono apps-truncate" title={row.sha256}>{row.sha256.slice(0, 16)}…</span>,
    },
  ];

  return (
    <div className="workspace-page apps-workspace">
      <Link className="apps-back" to="/apps/store">
        <ArrowLeft size={16} aria-hidden="true" /> {t("apps.detail.back")}
      </Link>

      <header className="f-workspace-heading app-detail-heading">
        <div className="app-detail-heading__main">
          <span className={`app-card__icon app-card__icon--${category}`}>{appIcon(category)}</span>
          <div>
            <h1>{summary.name}</h1>
            <p>{summary.description ?? summary.slug}</p>
          </div>
        </div>
        {canWrite && summary.source !== "builtin" && (
          <div className="f-workspace-actions">
            <Button variant="quiet" onClick={() => setConfirming(true)}>
              {t("apps.detail.delete")}
            </Button>
          </div>
        )}
      </header>

      <dl className="apps-meta">
        <div><dt>{t("apps.detail.slug")}</dt><dd className="mono">{summary.slug}</dd></div>
        <div><dt>{t("apps.table.version")}</dt><dd className="mono">{summary.currentVersion ?? "—"}</dd></div>
        <div><dt>{t("apps.card.category")}</dt><dd>{t(categoryKey(category))}</dd></div>
        <div><dt>{t("apps.table.source")}</dt><dd>{t(summary.source === "builtin" ? "apps.source.builtin" : "apps.source.uploaded")}</dd></div>
        <div><dt>{t("apps.table.system")}</dt><dd>{t(summary.system ? "apps.kind.system" : "apps.kind.regular")}</dd></div>
        <div><dt>{t("apps.table.deployments")}</dt><dd className="mono">{summary.deploymentCount}</dd></div>
      </dl>

      <div className="app-detail-layout">
        <div className="app-detail-main">
          {parsed ? (
            <AppBlueprint manifest={parsed} />
          ) : (
            <p className="apps-notice" role="status">{t("apps.blueprint.parseFailed")}</p>
          )}

          <section className="apps-section" aria-labelledby="app-versions">
            <h2 id="app-versions">{t("apps.detail.versions")}</h2>
            <ResourceTable caption={t("apps.detail.versions")} rows={versions} columns={columns} rowKey={(row) => row.id} />
          </section>

          <ManifestSource source={source} />
        </div>

        <aside className="app-detail-aside">
          <section className="app-deploy-card" aria-labelledby="app-deploy">
            <h2 id="app-deploy">{t("apps.detail.deploy")}</h2>
            <dl className="app-deploy-card__facts">
              <div>
                <dt>{t("apps.table.version")}</dt>
                <dd className="mono">{summary.currentVersion ?? "—"}</dd>
              </div>
              <div>
                <dt>{t("apps.table.updated")}</dt>
                <dd className="mono">{formatDateTime(summary.updatedAt, lang)}</dd>
              </div>
              <div>
                <dt>{t("apps.table.deployments")}</dt>
                <dd className="mono">{summary.deploymentCount}</dd>
              </div>
            </dl>
            {canDeploy ? (
              <Button variant="primary" onClick={() => navigate(`/apps/packages/${summary.id}/deploy${deployQuery}`)}>
                {t("apps.detail.deploy")}
              </Button>
            ) : (
              <p className="f-field__hint">{t("apps.detail.noDeployPermission")}</p>
            )}
          </section>
        </aside>
      </div>

      {confirming && (
        <ConfirmDialog
          title={t("apps.detail.delete")}
          message={t("apps.confirm.deletePackage", { name: summary.name })}
          confirmLabel={t("apps.detail.delete")}
          busy={remove.isPending}
          onConfirm={() => remove.mutate()}
          onClose={() => setConfirming(false)}
        />
      )}
    </div>
  );
}

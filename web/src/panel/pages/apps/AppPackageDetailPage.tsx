import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft } from "lucide-react";
import { useState } from "react";
import { Link, useNavigate, useParams } from "react-router-dom";
import { appsApi, errorMessage } from "@/panel/api";
import type { AppPackageVersionSummary } from "@/shared/api/types";
import { ResourceTable, type ResourceColumn } from "@/shared/components/layout/ResourceTable";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { formatDateTime } from "@/shared/lib/format";
import "../identity/shared/IdentityWorkspace.css";
import "./AppStoreWorkspace.css";

export function AppPackageDetailPage() {
  const { id } = useParams();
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

  const remove = useMutation({
    mutationFn: () => appsApi.packages.remove(id!),
    onSuccess: () => {
      notify("success", t("apps.detail.delete"));
      queryClient.invalidateQueries({ queryKey: ["app-packages"] });
      queryClient.invalidateQueries({ queryKey: ["app-store-summary"] });
      navigate("/apps");
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  if (detail.isLoading) return <div className="identity-workspace"><DetailSkeleton label={t("common.loading")} /></div>;
  if (!detail.data) return null;

  const { summary, versions, manifest } = detail.data;
  const canWrite = hasPermission(user, "apps.write");
  const canDeploy = hasPermission(user, "apps.deploy");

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
    <div className="identity-workspace apps-workspace">
      <Link className="apps-back" to="/apps">
        <ArrowLeft size={16} aria-hidden="true" /> {t("apps.detail.back")}
      </Link>

      <header className="f-workspace-heading">
        <div>
          <h1>{summary.name}</h1>
          <p>{summary.description ?? summary.slug}</p>
        </div>
        <div className="f-workspace-actions">
          {canWrite && (
            <Button variant="quiet" onClick={() => setConfirming(true)}>
              {t("apps.detail.delete")}
            </Button>
          )}
          {canDeploy && (
            <Button variant="primary" onClick={() => navigate(`/apps/packages/${summary.id}/deploy`)}>
              {t("apps.detail.deploy")}
            </Button>
          )}
        </div>
      </header>

      <dl className="apps-meta">
        <div><dt>slug</dt><dd className="mono">{summary.slug}</dd></div>
        <div><dt>{t("apps.table.version")}</dt><dd className="mono">{summary.currentVersion ?? "—"}</dd></div>
        <div><dt>{t("apps.table.source")}</dt><dd>{t(summary.source === "builtin" ? "apps.source.builtin" : "apps.source.uploaded")}</dd></div>
        <div><dt>{t("apps.table.system")}</dt><dd>{t(summary.system ? "apps.kind.system" : "apps.kind.regular")}</dd></div>
        <div><dt>{t("apps.table.deployments")}</dt><dd className="mono">{summary.deploymentCount}</dd></div>
      </dl>

      <section className="apps-section" aria-labelledby="app-versions">
        <h2 id="app-versions">{t("apps.detail.versions")}</h2>
        <ResourceTable caption={t("apps.detail.versions")} rows={versions} columns={columns} rowKey={(row) => row.id} />
      </section>

      <section className="apps-section" aria-labelledby="app-manifest">
        <h2 id="app-manifest">{t("apps.detail.manifest")}</h2>
        <pre className="apps-manifest mono" tabIndex={0}>{manifest}</pre>
      </section>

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

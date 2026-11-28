import type { DeploymentPluginCatalog, GlobalPlugins } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { AdvancedPatchButton } from "../shared/AdvancedPatchButton";
import { shortHash } from "../shared/gatewayFormat";

export function GlobalPluginsLeaf({
  deploymentName,
  data,
  catalog,
  typedCount,
  schemaCount,
  canWrite,
}: {
  deploymentName: string;
  data: GlobalPlugins | null;
  catalog: DeploymentPluginCatalog | null;
  typedCount: number;
  schemaCount: number;
  canWrite: boolean;
}) {
  const { t, lang } = useI18n();
  const plugins = Object.keys(data?.plugins ?? {});

  return (
    <DetailLeaf
      recordLabel={t("gateway.globalPlugins.leafRecord")}
      title={deploymentName}
      subtitle={catalog?.apisixVersion ?? "APISIX"}
      status={{
        status: plugins.length > 0 ? "active" : "pending",
        label: plugins.length > 0
          ? t("gateway.globalPlugins.configured")
          : t("gateway.globalPlugins.notConfigured"),
      }}
      footerLeft="gateway.global_plugins"
      footerRight={data ? formatDateTime(data.updatedAt, lang) : "—"}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("gateway.globalPlugins.catalogHash")}</dt>
          <dd className="tnum">{shortHash(catalog?.catalogHash)}</dd>
        </div>
        <div>
          <dt>{t("gateway.globalPlugins.catalogUpdated")}</dt>
          <dd className="tnum">{formatDateTime(catalog?.updatedAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("gateway.globalPlugins.typedAvailable")}</dt>
          <dd className="tnum">{typedCount}</dd>
        </div>
        <div>
          <dt>{t("gateway.globalPlugins.schemaAvailable")}</dt>
          <dd className="tnum">{schemaCount}</dd>
        </div>
        <div>
          <dt>{t("gateway.routes.pluginsTitle")}</dt>
          <dd className="tnum">{plugins.length}</dd>
        </div>
        <div>
          <dt>{t("common.updated")}</dt>
          <dd className="tnum">{data ? formatDateTime(data.updatedAt, lang) : "—"}</dd>
        </div>
      </dl>

      <p className="hint">{t("gateway.globalPlugins.systemHint")}</p>

      {canWrite && data && plugins.length > 0 ? (
        <div className="leaf-actions">
          <AdvancedPatchButton
            deploymentId={data.deploymentId}
            kind="global_rule"
            resourceId={data.deploymentId}
          />
        </div>
      ) : null}

      <h3>{t("gateway.globalPlugins.configuredTitle")}</h3>
      {plugins.length === 0 ? (
        <p className="hint">{t("gateway.globalPlugins.none")}</p>
      ) : (
        <ul className="leaf-refs">
          {plugins.map((plugin) => (
            <li key={plugin} className="ref ref--medium">
              <i aria-hidden="true" />
              <span>{plugin}</span>
              <b>
                {Object.keys((data?.plugins[plugin] as Record<string, unknown>) ?? {}).length}
              </b>
            </li>
          ))}
        </ul>
      )}

      {catalog && catalog.rejected.length > 0 ? (
        <>
          <h3>{t("gateway.globalPlugins.rejected")}</h3>
          <p className="hint">{catalog.rejected.join(", ")}</p>
        </>
      ) : null}
    </DetailLeaf>
  );
}

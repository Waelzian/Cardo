import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { ApiError, errorMessage, globalPluginsApi } from "@/api";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { useToast } from "@/components/ui/Toast";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { formatDate } from "@/lib/format";
import { PluginEditor, toPluginPayload } from "../shared/plugins/PluginEditor";
import {
  filterByPosition,
  unavailableConfigured,
  type PluginValues,
} from "../shared/plugins/pluginModel";
import { useDeploymentPlugins } from "../shared/plugins/useDeploymentPlugins";
import { shortHash } from "../shared/gatewayFormat";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { GlobalPluginsLeaf } from "./GlobalPluginsLeaf";

export function GlobalPluginsPage() {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [value, setValue] = useState<PluginValues>({});
  const [version, setVersion] = useState<string | null>(null);
  const [jsonErrors, setJsonErrors] = useState(false);
  const [serverErrors, setServerErrors] = useState<Record<string, string[]> | null>(null);
  const [clearSecrets, setClearSecrets] = useState<string[]>([]);
  const loadedKey = useRef<string | null>(null);
  const canWrite = hasPermission(user, "gateway.write");

  const global = useQuery({
    queryKey: ["gateway-global-plugins", scope.depId],
    queryFn: () => globalPluginsApi.get(scope.depId!),
    enabled: Boolean(scope.depId),
  });
  const { catalog, httpSchemas, loading: pluginsLoading, error: pluginsError, probed } =
    useDeploymentPlugins(scope.depId);

  useEffect(() => {
    if (!scope.depId || !global.data) {
      return;
    }

    const key = `${scope.depId}:${global.data.updatedAt}`;
    if (loadedKey.current === key) {
      return;
    }

    loadedKey.current = key;
    setValue((global.data.plugins as PluginValues | undefined) ?? {});
    setVersion(global.data.version ?? null);
  }, [global.data, scope.depId]);

  const context = { position: "global", apiKey: false, upstreamScheme: null };
  const typed = filterByPosition(catalog?.typed ?? [], "global");
  const schemaPlugins = filterByPosition(catalog?.schemaDriven ?? [], "global");
  const unavailable = pluginsLoading || !probed
    ? {}
    : unavailableConfigured(value, [...typed, ...schemaPlugins], context);
  const hasUnavailable = Object.keys(unavailable).length > 0;
  const deploymentName =
    scope.deployments.find((item) => item.id === scope.depId)?.name ?? "—";

  const save = useMutation({
    mutationFn: () =>
      globalPluginsApi.save(scope.depId!, {
        plugins: toPluginPayload(value),
        clearPluginSecrets: clearSecrets,
        version,
      }),
    onSuccess: (saved) => {
      setVersion(saved.version ?? null);
      setServerErrors(null);
      setClearSecrets([]);
      notify("success", t("gateway.globalPlugins.saved"));
      queryClient.invalidateQueries({ queryKey: ["gateway-global-plugins", scope.depId] });
      queryClient.invalidateQueries({ queryKey: ["gateway-changeset"] });
    },
    onError: (err) => {
      setServerErrors(err instanceof ApiError ? (err.fieldErrors ?? null) : null);
      notify("error", errorMessage(err));
    },
  });

  const configured = Object.keys(value).length;
  const updatedAt = global.data?.updatedAt ?? null;
  const loaded = Boolean(global.data && global.data.deploymentId === scope.depId);

  return (
    <div className="page">
      <PageHeader
        title={t("gateway.globalPlugins.title")}
        subtitle={t("gateway.globalPlugins.subtitle")}
        actions={
          canWrite && scope.depId ? (
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => save.mutate()}
              disabled={save.isPending || jsonErrors || !loaded || pluginsLoading || hasUnavailable}
            >
              {save.isPending ? t("common.saving") : t("common.save")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("gateway.globalPlugins.configuredTitle"), value: configured },
          { label: t("gateway.globalPlugins.typedAvailable"), value: typed.length },
          { label: t("gateway.globalPlugins.schemaAvailable"), value: schemaPlugins.length },
          { label: t("common.updated"), value: updatedAt ? formatDate(updatedAt, lang) : "—" },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("gateway.globalPlugins.title")}>
          {!scope.depId ? (
            <GatewayScopeEmpty />
          ) : (
            <>
              <div className="table-toolbar">
                <span className="cell-strong">{deploymentName}</span>
                <span className="tag tag--dim tnum">
                  {shortHash(catalog?.catalogHash)}
                </span>
                <span className="toolbar-count tnum">
                  {t("gateway.globalPlugins.positionFilter")}
                </span>
              </div>

              <div
                className={
                  canWrite && loaded && !pluginsLoading && !global.isError
                    ? "plugin-page plugin-page--fill"
                    : "plugin-page"
                }
              >
                {global.isError ? (
                  <p className="hint">{errorMessage(global.error)}</p>
                ) : !loaded ? (
                  <div className="loading-block">
                    <span className="spinner" aria-hidden="true" />
                    {t("common.loading")}
                  </div>
                ) : pluginsLoading ? (
                  <div className="loading-block">
                    <span className="spinner" aria-hidden="true" />
                    {t("common.loading")}
                  </div>
                ) : canWrite ? (
                  <PluginEditor
                    typed={typed}
                    schemaPlugins={schemaPlugins}
                    schemas={httpSchemas}
                    value={value}
                    onChange={setValue}
                    onJsonErrorChange={setJsonErrors}
                    context={context}
                    unavailable={unavailable}
                    catalog={{ loading: pluginsLoading, error: pluginsError, probed }}
                    emptyLabel={t("gateway.globalPlugins.nothingAvailable")}
                    serverErrors={serverErrors}
                    onClearSecretsChange={setClearSecrets}
                  />
                ) : configured === 0 ? (
                  <p className="hint">{t("gateway.globalPlugins.none")}</p>
                ) : (
                  <>
                    <p className="hint">{t("gateway.globalPlugins.readOnly")}</p>
                    <ul className="leaf-refs">
                      {Object.keys(value).map((plugin) => (
                        <li key={plugin} className="ref ref--medium">
                          <i aria-hidden="true" />
                          <span>{plugin}</span>
                          <b>{Object.keys(value[plugin] ?? {}).length}</b>
                        </li>
                      ))}
                    </ul>
                  </>
                )}
              </div>

              <footer className="list-foot">
                <span>{t("gateway.globalPlugins.probeHint")}</span>
                <span className="tnum">{configured}</span>
              </footer>
            </>
          )}
        </section>

        {scope.depId ? (
          <GlobalPluginsLeaf
            deploymentName={deploymentName}
            data={global.data ?? null}
            catalog={catalog}
            typedCount={typed.length}
            schemaCount={schemaPlugins.length}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("gateway.globalPlugins.title")}</h2>
            <p>{t("gateway.globalPlugins.noDeployment")}</p>
          </aside>
        )}
      </div>
    </div>
  );
}

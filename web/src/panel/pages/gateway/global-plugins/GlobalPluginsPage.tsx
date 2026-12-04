import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useEffect, useRef, useState } from "react";
import { ApiError, errorMessage, globalPluginsApi, pluginMetadataApi } from "@/panel/api";
import { WorkspaceHeading, WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { EmptyState, ListSkeleton, StatusBadge, SummarySkeleton } from "@/shared/components/ui/Feedback";
import { useToast } from "@/shared/components/ui/Toast";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { formatDateTime } from "@/shared/lib/format";
import { PluginEditor, toPluginPayload } from "../shared/plugins/PluginEditor";
import {
  filterByPosition,
  unavailableConfigured,
  type PluginValues,
} from "../shared/plugins/pluginModel";
import { useDeploymentPlugins } from "../shared/plugins/useDeploymentPlugins";
import { shortHash } from "../shared/gatewayFormat";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { GlobalPluginsNav, type GlobalPluginsSection } from "./GlobalPluginsNav";
import { PluginMetadataSection } from "./PluginMetadataSection";
import "../../identity/shared/IdentityWorkspace.css";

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
  const [section, setSection] = useState<GlobalPluginsSection>("plugins");
  const loadedKey = useRef<string | null>(null);
  const canWrite = hasPermission(user, "gateway.write");

  const global = useQuery({
    queryKey: ["gateway-global-plugins", scope.depId],
    queryFn: () => globalPluginsApi.get(scope.depId!),
    enabled: Boolean(scope.depId),
  });
  const metadata = useQuery({
    queryKey: ["gateway-plugin-metadata", scope.depId],
    queryFn: () => pluginMetadataApi.list(scope.depId!),
    enabled: Boolean(scope.depId),
  });
  const { catalog, httpSchemas, loading: pluginsLoading, error: pluginsError, probed } =
    useDeploymentPlugins(scope.depId);

  useEffect(() => {
    if (!scope.depId || !global.data) return;

    const key = `${scope.depId}:${global.data.updatedAt}`;
    if (loadedKey.current === key) return;

    loadedKey.current = key;
    setValue((global.data.plugins as PluginValues | undefined) ?? {});
    setVersion(global.data.version ?? null);
  }, [global.data, scope.depId]);

  const context = { position: "global", apiKey: false, upstreamScheme: null, plane: "none" as const };
  const typed = filterByPosition(catalog?.typed ?? [], "global");
  const schemaPlugins = filterByPosition(catalog?.schemaDriven ?? [], "global");
  const unavailable = pluginsLoading || !probed
    ? {}
    : unavailableConfigured(value, [...typed, ...schemaPlugins], context);
  const hasUnavailable = Object.keys(unavailable).length > 0;
  const deploymentName = scope.deployments.find((item) => item.id === scope.depId)?.name ?? "—";

  const save = useMutation({
    mutationFn: () => globalPluginsApi.save(scope.depId!, {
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
  const metadataItems = metadata.data?.items ?? [];
  const metadataConfigured = metadataItems.filter((item) => item.values !== null).length;
  const metadataUpdated = metadataItems.reduce<string | null>(
    (latest, item) => (item.updatedAt && (!latest || item.updatedAt > latest) ? item.updatedAt : latest),
    null,
  );

  return (
    <div className="identity-workspace">
      <WorkspaceHeading
        title={t("gateway.globalPlugins.title")}
        description={t("gateway.globalPlugins.subtitle")}
        actions={section === "plugins" && canWrite && scope.depId ? (
          <Button variant="primary" onClick={() => save.mutate()} busy={save.isPending}
            disabled={jsonErrors || !loaded || pluginsLoading || hasUnavailable}>
            {save.isPending ? t("common.saving") : t("common.save")}
          </Button>
        ) : null}
      />

      <GlobalPluginsNav
        section={section}
        onChange={setSection}
        pluginConfigured={configured}
        typedCount={typed.length}
        schemaCount={schemaPlugins.length}
        pluginUpdatedAt={updatedAt}
        metadataConfigured={metadataConfigured}
        metadataAvailable={metadataItems.length}
        metadataProbedAt={metadata.data?.probedAt ?? null}
        metadataUpdatedAt={metadataUpdated}
      />

      {section === "metadata" ? (
        <PluginMetadataSection
          deploymentName={deploymentName}
          items={metadataItems}
          probedAt={metadata.data?.probedAt ?? null}
          loading={metadata.isLoading}
          error={metadata.error}
          canWrite={canWrite}
        />
      ) : !scope.depId ? (
        scope.loading ? <SummarySkeleton label={t("common.loading")} cells={2} /> : <GatewayScopeEmpty />
      ) : (
        <>
          <div className="identity-toolbar">
            <span className="mono">{deploymentName}</span>
            <StatusBadge>{shortHash(catalog?.catalogHash)}</StatusBadge>
            <span className="f-muted">{t("gateway.globalPlugins.positionFilter")}</span>
            <span className="identity-toolbar-count">{configured}</span>
          </div>

          {global.isError ? (
            <div className="f-load-error" role="alert">
              <h2>{t("gateway.globalPlugins.loadError")}</h2>
              <p>{errorMessage(global.error)}</p>
              <Button size="small" onClick={() => { void global.refetch(); }}>{t("common.retry")}</Button>
            </div>
          ) : !loaded || pluginsLoading ? (
            <ListSkeleton label={t("common.loading")} rows={5} />
          ) : canWrite ? (
            <div>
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
            </div>
          ) : configured === 0 ? (
            <EmptyState title={t("gateway.globalPlugins.none")} description={t("gateway.globalPlugins.readOnly")} />
          ) : (
            <ul className="identity-list">
              {Object.keys(value).map((plugin) => (
                <li key={plugin}>
                  <span className="mono">{plugin}</span>
                  <b>{Object.keys(value[plugin] ?? {}).length}</b>
                </li>
              ))}
            </ul>
          )}

          <WorkspaceSection title={t("gateway.globalPlugins.configuredTitle")}>
            <dl className="f-meta">
              <div><dt>{t("gateway.globalPlugins.catalogHash")}</dt><dd className="mono">{shortHash(catalog?.catalogHash)}</dd></div>
              <div><dt>{t("gateway.globalPlugins.catalogUpdated")}</dt><dd>{formatDateTime(catalog?.updatedAt, lang)}</dd></div>
              <div><dt>{t("gateway.globalPlugins.typedAvailable")}</dt><dd>{typed.length}</dd></div>
              <div><dt>{t("gateway.globalPlugins.schemaAvailable")}</dt><dd>{schemaPlugins.length}</dd></div>
              <div><dt>{t("gateway.routes.pluginsTitle")}</dt><dd>{configured}</dd></div>
              <div><dt>{t("common.updated")}</dt><dd>{updatedAt ? formatDateTime(updatedAt, lang) : "—"}</dd></div>
            </dl>
            <p className="f-field__hint">{t("gateway.globalPlugins.systemHint")}</p>
            {catalog && catalog.rejected.length > 0 ? (
              <p className="f-field__hint">{t("gateway.globalPlugins.rejected")}: {catalog.rejected.join(", ")}</p>
            ) : null}
          </WorkspaceSection>

          <p className="f-field__hint">{t("gateway.globalPlugins.probeHint")}</p>
        </>
      )}
    </div>
  );
}

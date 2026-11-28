import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus, Upload } from "lucide-react";
import { useState } from "react";
import { errorMessage, pluginCatalogApi, pluginOverridesApi, pluginPacksApi } from "@/api";
import type { PluginOverride, PluginPack } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { Tabs } from "@/components/layout/Tabs";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useDeploymentScope } from "@/hooks/deploymentScope";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import { hasPermission } from "@/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { PluginOverrideDialog } from "./PluginOverrideDialog";
import { PluginPackDialog } from "./PluginPackDialog";
import { PluginPackImportDialog } from "./PluginPackImportDialog";
import { PluginPackVersionsDialog } from "./PluginPackVersionsDialog";
import { PluginInstallationsPanel } from "./PluginInstallationsPanel";
import { PluginAgentsPanel } from "./PluginAgentsPanel";

type Tab = "packs" | "installations" | "agents" | "overrides";

const positionLabels: Record<string, MessageKey> = {
  route: "gateway.pluginPacks.position.route",
  global: "gateway.pluginPacks.position.global",
  consumer_group: "gateway.pluginPacks.position.consumer_group",
  stream: "gateway.pluginPacks.position.stream",
};

export function PluginPacksPage() {
  const { t } = useI18n();
  const { notify } = useToast();
  const { user } = useSession();
  const scope = useDeploymentScope();
  const queryClient = useQueryClient();
  const [tab, setTab] = useState<Tab>("packs");
  const [packForm, setPackForm] = useState<{ pack: PluginPack | null } | null>(null);
  const [importOpen, setImportOpen] = useState(false);
  const [deletePack, setDeletePack] = useState<PluginPack | null>(null);
  const [versionsPack, setVersionsPack] = useState<PluginPack | null>(null);
  const [overrideFor, setOverrideFor] = useState<{ plugin: string; current: PluginOverride | null } | null>(null);
  const [clearOverride, setClearOverride] = useState<string | null>(null);
  const canWrite = hasPermission(user, "gateway.write");

  const packs = useQuery({ queryKey: ["gateway-plugin-packs"], queryFn: pluginPacksApi.list });
  const overrides = useQuery({
    queryKey: ["gateway-plugin-overrides", scope.depId],
    queryFn: () => pluginOverridesApi.list(scope.depId!),
    enabled: Boolean(scope.depId),
  });
  const catalog = useQuery({
    queryKey: ["gateway-plugin-catalog", scope.depId],
    queryFn: () => pluginCatalogApi.deployment(scope.depId!),
    enabled: Boolean(scope.depId),
  });

  const removePack = useMutation({
    mutationFn: (id: string) => pluginPacksApi.remove(id),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.deleted"));
      setDeletePack(null);
      queryClient.invalidateQueries({ queryKey: ["gateway-plugin-packs"] });
      queryClient.invalidateQueries({ queryKey: ["gateway-plugin-catalog"] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const removeOverride = useMutation({
    mutationFn: (plugin: string) => pluginOverridesApi.remove(scope.depId!, plugin),
    onSuccess: () => {
      notify("success", t("gateway.pluginPacks.overrideDeleted"));
      setClearOverride(null);
      queryClient.invalidateQueries({ queryKey: ["gateway-plugin-overrides", scope.depId] });
      queryClient.invalidateQueries({ queryKey: ["gateway-plugin-catalog", scope.depId] });
    },
    onError: (err) => notify("error", errorMessage(err)),
  });

  const packItems = packs.data?.items ?? [];
  const overrideItems = overrides.data?.items ?? [];
  const overrideByName = new Map(overrideItems.map((item) => [item.pluginName, item]));
  const plugins = [
    ...(catalog.data?.typed ?? []),
    ...(catalog.data?.schemaDriven ?? []),
  ]
    .filter((item, index, all) => all.findIndex((other) => other.name === item.name) === index)
    .sort((left, right) => left.name.localeCompare(right.name));

  return (
    <div className="page">
      <PageHeader
        title={t("gateway.pluginPacks.title")}
        subtitle={t("gateway.pluginPacks.subtitle")}
        actions={
          canWrite ? (
            <>
              <button type="button" className="btn" onClick={() => setImportOpen(true)}>
                <Upload size={14} strokeWidth={1.5} aria-hidden="true" />
                {t("gateway.pluginPacks.import")}
              </button>
              <button type="button" className="btn btn-primary" onClick={() => setPackForm({ pack: null })}>
                <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
                {t("gateway.pluginPacks.create")}
              </button>
            </>
          ) : null
        }
      />

      <Tabs
        value={tab}
        onChange={setTab}
        ariaLabel={t("gateway.pluginPacks.title")}
        items={[
          { key: "packs", label: t("gateway.pluginPacks.tabPacks"), count: packItems.length },
          { key: "installations", label: t("gateway.pluginPacks.tabInstallations") },
          { key: "agents", label: t("gateway.pluginPacks.tabAgents") },
          { key: "overrides", label: t("gateway.pluginPacks.tabOverrides"), count: overrideItems.length },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("gateway.pluginPacks.title")}>
          {tab === "installations" ? (
            !scope.depId ? (
              <GatewayScopeEmpty />
            ) : (
              <PluginInstallationsPanel deploymentId={scope.depId} canWrite={canWrite} />
            )
          ) : tab === "agents" ? (
            !scope.depId ? (
              <GatewayScopeEmpty />
            ) : (
              <PluginAgentsPanel deploymentId={scope.depId} canWrite={canWrite} />
            )
          ) : tab === "packs" ? (
            packs.isLoading ? (
              <div className="loading-block"><span className="spinner" aria-hidden="true" />{t("common.loading")}</div>
            ) : packItems.length === 0 ? (
              <div className="table-empty">
                <h2>{t("gateway.pluginPacks.empty")}</h2>
                <p>{t("gateway.pluginPacks.emptyHint")}</p>
              </div>
            ) : (
              <div className="table-scroll">
                <table className="data-table">
                  <thead>
                    <tr>
                      <th>{t("gateway.pluginPacks.name")}</th>
                      <th>{t("gateway.pluginPacks.packageVersion")}</th>
                      <th>{t("gateway.pluginPacks.positions")}</th>
                      <th>{t("gateway.pluginPacks.status")}</th>
                      <th>{t("gateway.pluginPacks.source")}</th>
                      <th />
                    </tr>
                  </thead>
                  <tbody>
                    {packItems.map((pack) => (
                      <tr key={pack.id}>
                        <td>
                          <div className="cell-primary">
                            <b>{pack.displayName}</b>
                            <span>{pack.name}</span>
                          </div>
                        </td>
                        <td className="tnum">{pack.packageVersion}</td>
                        <td>{pack.positions.map((item) => t(positionLabels[item] ?? "gateway.pluginPacks.position.route")).join(" · ")}</td>
                        <td>{t(pack.status === "active" ? "gateway.pluginPacks.active" : "gateway.pluginPacks.disabled")}</td>
                        <td>{pack.source}</td>
                        <td className="cell-action">
                          <>
                            <button type="button" className="btn btn-small" onClick={() => setVersionsPack(pack)}>
                              {t("gateway.pluginPacks.versions")}
                            </button>
                            {canWrite ? (
                              <>
                                {pack.versions.some((version) => version.hasArchive) ? null : (
                                  <button type="button" className="btn btn-small" onClick={() => setPackForm({ pack })}>
                                    {t("common.edit")}
                                  </button>
                                )}
                                <button type="button" className="btn btn-small btn-quiet" onClick={() => setDeletePack(pack)}>
                                  {t("common.delete")}
                                </button>
                              </>
                            ) : null}
                          </>
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )
          ) : !scope.depId ? (
            <GatewayScopeEmpty />
          ) : catalog.isLoading || overrides.isLoading ? (
            <div className="loading-block"><span className="spinner" aria-hidden="true" />{t("common.loading")}</div>
          ) : (
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>{t("gateway.pluginPacks.plugin")}</th>
                    <th>{t("gateway.pluginPacks.available")}</th>
                    <th>{t("gateway.pluginPacks.positions")}</th>
                    <th>{t("gateway.pluginPacks.overrideState")}</th>
                    <th />
                  </tr>
                </thead>
                <tbody>
                  {plugins.map((plugin) => {
                    const current = overrideByName.get(plugin.name) ?? null;
                    return (
                      <tr key={plugin.name}>
                        <td>
                          <div className="cell-primary">
                            <b>{plugin.name}</b>
                            <span>{plugin.warning ?? plugin.source}</span>
                          </div>
                        </td>
                        <td>{plugin.available ? t("gateway.pluginPacks.loaded") : t("gateway.pluginPacks.notLoaded")}</td>
                        <td>{plugin.positions.map((item) => t(positionLabels[item] ?? "gateway.pluginPacks.position.route")).join(" · ")}</td>
                        <td>
                          {current
                            ? current.enabled
                              ? t("gateway.pluginPacks.overrideEnabled")
                              : t("gateway.pluginPacks.overrideDisabled")
                            : t("gateway.pluginPacks.overrideInherit")}
                        </td>
                        <td className="cell-action">
                          {canWrite ? (
                            <>
                              <button
                                type="button"
                                className="btn btn-small"
                                onClick={() => setOverrideFor({ plugin: plugin.name, current })}
                              >
                                {t("common.edit")}
                              </button>
                              {current ? (
                                <button
                                  type="button"
                                  className="btn btn-small btn-quiet"
                                  onClick={() => setClearOverride(plugin.name)}
                                >
                                  {t("gateway.pluginPacks.resetOverride")}
                                </button>
                              ) : null}
                            </>
                          ) : null}
                        </td>
                      </tr>
                    );
                  })}
                </tbody>
              </table>
            </div>
          )}
        </section>
      </div>

      {packForm ? (
        <PluginPackDialog
          pack={packForm.pack}
          onClose={() => setPackForm(null)}
          onSaved={() => {
            setPackForm(null);
            queryClient.invalidateQueries({ queryKey: ["gateway-plugin-packs"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-plugin-catalog"] });
          }}
        />
      ) : null}

      {versionsPack ? (
        <PluginPackVersionsDialog
          pack={versionsPack}
          canWrite={canWrite}
          onClose={() => setVersionsPack(null)}
        />
      ) : null}

      {importOpen ? (
        <PluginPackImportDialog
          onClose={() => setImportOpen(false)}
          onSaved={() => {
            setImportOpen(false);
            queryClient.invalidateQueries({ queryKey: ["gateway-plugin-packs"] });
            queryClient.invalidateQueries({ queryKey: ["gateway-plugin-catalog"] });
          }}
        />
      ) : null}

      {overrideFor && scope.depId ? (
        <PluginOverrideDialog
          deploymentId={scope.depId}
          plugin={overrideFor.plugin}
          current={overrideFor.current}
          onClose={() => setOverrideFor(null)}
          onSaved={() => {
            setOverrideFor(null);
            queryClient.invalidateQueries({ queryKey: ["gateway-plugin-overrides", scope.depId] });
            queryClient.invalidateQueries({ queryKey: ["gateway-plugin-catalog", scope.depId] });
          }}
        />
      ) : null}

      {deletePack ? (
        <ConfirmDialog
          title={t("gateway.pluginPacks.deleteTitle")}
          message={deletePack.name}
          busy={removePack.isPending}
          onConfirm={() => removePack.mutate(deletePack.id)}
          onClose={() => setDeletePack(null)}
        />
      ) : null}

      {clearOverride ? (
        <ConfirmDialog
          title={t("gateway.pluginPacks.resetOverride")}
          message={clearOverride}
          busy={removeOverride.isPending}
          onConfirm={() => removeOverride.mutate(clearOverride)}
          onClose={() => setClearOverride(null)}
        />
      ) : null}
    </div>
  );
}

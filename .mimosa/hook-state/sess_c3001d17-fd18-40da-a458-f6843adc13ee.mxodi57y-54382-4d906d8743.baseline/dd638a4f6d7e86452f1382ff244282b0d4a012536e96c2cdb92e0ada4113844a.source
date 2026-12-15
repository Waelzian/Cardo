import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus, Upload } from "lucide-react";
import { useState } from "react";
import { errorMessage, pluginCatalogApi, pluginOverridesApi, pluginPacksApi } from "@/panel/api";
import type { PluginOverride, PluginPack } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { TableSkeleton } from "@/shared/components/ui/Feedback";
import { LoadError } from "@/shared/components/ui/LoadError";
import { FocusTabs } from "@/shared/components/ui/FocusTabs";
import { useToast } from "@/shared/components/ui/Toast";
import { useDeploymentScope } from "@/panel/hooks/deploymentScope";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GatewayScopeEmpty } from "../shared/GatewayScopeEmpty";
import { PluginAgentsPanel } from "./PluginAgentsPanel";
import { PluginInstallationsPanel } from "./PluginInstallationsPanel";
import { PluginOverrideDialog } from "./PluginOverrideDialog";
import { PluginOverridesTable } from "./PluginOverridesTable";
import { PluginPackDialog } from "./PluginPackDialog";
import { PluginPackImportDialog } from "./PluginPackImportDialog";
import { PluginPacksTable } from "./PluginPacksTable";
import { PluginPackVersionsDialog } from "./PluginPackVersionsDialog";
import "../../identity/shared/IdentityWorkspace.css";

type Tab = "packs" | "installations" | "agents" | "overrides";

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
  const deployment = scope.deployments.find((item) => item.id === scope.depId) ?? null;
  const external = deployment?.kind === "external";
  const canInstall = canWrite && !external;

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

  const tabs = [
    { key: "packs" as const, label: t("gateway.pluginPacks.tabPacks"), count: packItems.length },
    { key: "installations" as const, label: t("gateway.pluginPacks.tabInstallations") },
    { key: "agents" as const, label: t("gateway.pluginPacks.tabAgents") },
    { key: "overrides" as const, label: t("gateway.pluginPacks.tabOverrides"), count: overrideItems.length },
  ].filter((item) => !external || (item.key !== "installations" && item.key !== "agents"));
  const activeTab: Tab = external && (tab === "installations" || tab === "agents") ? "packs" : tab;

  return (
    <div className="workspace-page">
      <WorkspaceHeading
        title={t("gateway.pluginPacks.title")}
        description={t("gateway.pluginPacks.subtitle")}
        actions={canWrite && (
          <>
            <Button variant="quiet" onClick={() => setImportOpen(true)}>
              <Upload size={17} aria-hidden="true" />{t("gateway.pluginPacks.import")}
            </Button>
            <Button variant="primary" onClick={() => setPackForm({ pack: null })}>
              <Plus size={17} aria-hidden="true" />{t("gateway.pluginPacks.create")}
            </Button>
          </>
        )}
      />

      {external ? <p className="f-notice" role="note">{t("gateway.pluginPacks.externalNotice")}</p> : null}
      <FocusTabs items={tabs} value={activeTab} onChange={setTab} ariaLabel={t("gateway.pluginPacks.title")} />

      {activeTab === "installations" ? (
        !scope.depId ? <GatewayScopeEmpty /> : (
          <PluginInstallationsPanel deploymentId={scope.depId} canWrite={canInstall} />
        )
      ) : activeTab === "agents" ? (
        !scope.depId ? <GatewayScopeEmpty /> : (
          <PluginAgentsPanel deploymentId={scope.depId} canWrite={canInstall} />
        )
      ) : activeTab === "packs" ? (
        packs.isError && !packs.data ? (
          <LoadError title={t("gateway.pluginPacks.loadError")} message={errorMessage(packs.error)} onRetry={() => { void packs.refetch(); }} />
        ) : packs.isLoading ? <TableSkeleton label={t("common.loading")} columns={6} rows={4} /> : (
          <PluginPacksTable
            rows={packItems}
            canWrite={canWrite}
            onVersions={setVersionsPack}
            onEdit={(pack) => setPackForm({ pack })}
            onDelete={setDeletePack}
          />
        )
      ) : !scope.depId ? (
        <GatewayScopeEmpty />
      ) : catalog.isError && !catalog.data ? (
        <LoadError title={t("gateway.pluginPacks.loadError")} message={errorMessage(catalog.error)} onRetry={() => { void catalog.refetch(); }} />
      ) : catalog.isLoading || overrides.isLoading ? (
        <TableSkeleton label={t("common.loading")} columns={4} rows={4} />
      ) : (
        <PluginOverridesTable
          plugins={plugins}
          overrides={overrideByName}
          canWrite={canWrite}
          onEdit={(plugin, current) => setOverrideFor({ plugin, current })}
          onReset={setClearOverride}
        />
      )}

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
        <PluginPackVersionsDialog pack={versionsPack} canWrite={canWrite}
          onClose={() => setVersionsPack(null)} />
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

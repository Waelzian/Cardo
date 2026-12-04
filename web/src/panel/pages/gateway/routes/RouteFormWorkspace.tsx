import { ArrowLeft } from "lucide-react";
import { fieldError } from "@/panel/api";
import type { GatewayApplication, GatewayRoute, UpstreamCluster } from "@/shared/api/types";
import { WorkspaceFooter, WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { PluginEditor } from "../shared/plugins/PluginEditor";
import { RouteBasicsFields } from "./form/RouteBasicsFields";
import { RouteFormRail } from "./form/RouteFormRail";
import { RouteMatchFields } from "./form/RouteMatchFields";
import { RouteProtectionFields } from "./form/RouteProtectionFields";
import { RouteStreamFields } from "./form/RouteStreamFields";
import { RouteTrafficSplitFields } from "./form/RouteTrafficSplitFields";
import { useRouteForm } from "./useRouteForm";

export function RouteFormWorkspace({ deploymentId, identityMode, route, applications, clusters, onClose, onSaved }: {
  deploymentId: string;
  identityMode: "cardo" | "native" | "hybrid";
  route: GatewayRoute | null;
  applications: GatewayApplication[];
  clusters: UpstreamCluster[];
  onClose: () => void;
  onSaved: (route: GatewayRoute) => void;
}) {
  const { t } = useI18n();
  const form = useRouteForm({ deploymentId, identityMode, route, applications, clusters, onSaved });
  const { state, patch, activeSection, isStream } = form;
  const mode = t(route ? "gateway.routes.form.edit" : "gateway.routes.form.create");

  return (
    <div className="routes-editor">
      <Button type="button" size="small" variant="quiet" onClick={onClose} disabled={form.pending}>
        <ArrowLeft size={16} aria-hidden="true" />{t("gateway.routes.backToList")}
      </Button>
      <WorkspaceHeading title={route?.name ?? mode} description={route ? mode : undefined}
        status={<StatusBadge>{t("gateway.routes.draft")}</StatusBadge>} />
      <div className="routes-editor-body">
        <RouteFormRail sections={form.sections} active={activeSection}
          ariaLabel={t("gateway.routes.form.sections")} needsFixLabel={t("gateway.routes.form.needsFix")}
          onSelect={form.setActiveSection} />
        <div className="routes-fields">
          <div hidden={activeSection !== "basics"}>
            <RouteBasicsFields state={state} patch={patch} applications={applications} nameError={fieldError(form.error, "name")} />
          </div>
          {isStream ? (
            <div hidden={activeSection !== "stream"}><RouteStreamFields state={state} patch={patch} /></div>
          ) : (
            <>
              <div hidden={activeSection !== "match"}>
                <RouteMatchFields state={state} patch={patch} varsInvalid={form.varsInvalid} />
              </div>
              <div hidden={activeSection !== "protection"}>
                <RouteProtectionFields
                  state={state}
                  patch={patch}
                  identityMode={identityMode}
                  scopeOptions={form.scopeOptions}
                  hasResource={form.hasResource}
                  consumers={form.enabledConsumers}
                  groups={form.enabledGroups}
                />
              </div>
              <div hidden={activeSection !== "traffic"}>
                <RouteTrafficSplitFields state={state} patch={patch} clusters={clusters} primaryClusters={form.primaryClusters} />
              </div>
            </>
          )}
          <div hidden={activeSection !== "plugins"}><PluginEditor {...form.pluginEditorProps} /></div>
        </div>
      </div>
      <WorkspaceFooter actions={<>
        <Button variant="quiet" onClick={onClose} disabled={form.pending}>{t("common.cancel")}</Button>
        <Button variant="primary" onClick={() => form.save()} disabled={form.disabled} busy={form.pending}>
          {t(form.pending ? "common.saving" : "gateway.routes.saveDraft")}
        </Button>
      </>}>{t("gateway.routes.draftHint")}</WorkspaceFooter>
    </div>
  );
}

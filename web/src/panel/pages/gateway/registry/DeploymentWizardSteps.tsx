import type { Server } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { FormField, Input, Select, Switch } from "@/shared/components/ui/FormControls";
import { WorkspaceFields } from "@/shared/components/layout/FocusWorkspace";
import type { DeploymentWizardState } from "./deploymentWizardModel";

type Change = (patch: Partial<DeploymentWizardState>) => void;
type ErrorLookup = (field: string) => string | null;

export function DeploymentWizardBasicStep({
  state,
  errors,
  servers,
  onChange,
}: {
  state: DeploymentWizardState;
  errors: ErrorLookup;
  servers: Server[];
  onChange: Change;
}) {
  const { t } = useI18n();

  return (
    <WorkspaceFields>
      <FormField id="wizard-name" label={t("gateway.environments.name")} required error={errors("name")}>
        <Input value={state.name} autoFocus onChange={(e) => onChange({ name: e.target.value })} />
      </FormField>
      <FormField
        id="wizard-kind"
        label={t("gateway.registry.form.kind")}
        hint={state.kind === "managed"
          ? t("gateway.registry.kind.managedHint")
          : `${t("gateway.registry.kind.externalHint")} · ${t("gateway.deploymentWizard.externalNotice")}`}
      >
        <Select
          value={state.kind}
          onChange={(e) => onChange({ kind: e.target.value as "managed" | "external" })}
        >
          <option value="managed">{t("gateway.registry.kind.managed")}</option>
          <option value="external">{t("gateway.registry.kind.external")}</option>
        </Select>
      </FormField>
      <FormField
        id="wizard-identity-mode"
        label={t("gateway.security.identityMode")}
        hint={t("gateway.deploymentWizard.identityModeHint")}
      >
        <Select
          value={state.identityMode}
          onChange={(e) => onChange({ identityMode: e.target.value as DeploymentWizardState["identityMode"] })}
        >
          <option value="cardo">{t("gateway.security.mode.cardo")}</option>
          <option value="native">{t("gateway.security.mode.native")}</option>
          <option value="hybrid">{t("gateway.security.mode.hybrid")}</option>
        </Select>
      </FormField>
      <FormField id="wizard-host-node" label={t("gateway.environments.hostNode")} hint={t("gateway.environments.hostNodeHint")}>
        <Select value={state.hostNodeId} onChange={(e) => onChange({ hostNodeId: e.target.value })}>
          <option value="">{t("gateway.environments.hostNodeNone")}</option>
          {servers.map((server) => (
            <option key={server.id} value={server.id}>{server.name}</option>
          ))}
        </Select>
      </FormField>
      <FormField id="wizard-region-label" label={t("gateway.environments.regionLabel")} error={errors("regionLabel")}>
        <Input value={state.regionLabel} maxLength={100}
          onChange={(e) => onChange({ regionLabel: e.target.value })} />
      </FormField>
      <FormField id="wizard-sort" label={t("gateway.environments.sortOrder")}>
        <Input type="number" value={state.sortOrder}
          onChange={(e) => onChange({ sortOrder: Number(e.target.value) || 0 })} />
      </FormField>
      <FormField id="wizard-longitude" label={t("gateway.environments.longitude")}
        hint={t("gateway.environments.coordinatesHint")}>
        <Input type="number" step="0.0001" min={-180} max={180} value={state.longitude}
          onChange={(e) => onChange({ longitude: e.target.value })} />
      </FormField>
      <FormField id="wizard-latitude" label={t("gateway.environments.latitude")} error={errors("latitude")}>
        <Input type="number" step="0.0001" min={-90} max={90} value={state.latitude}
          onChange={(e) => onChange({ latitude: e.target.value })} />
      </FormField>
    </WorkspaceFields>
  );
}

export function DeploymentWizardInstanceStep({
  state,
  errors,
  onChange,
}: {
  state: DeploymentWizardState;
  errors: ErrorLookup;
  onChange: Change;
}) {
  const { t } = useI18n();

  return (
    <>
      <WorkspaceFields>
        <FormField id="wizard-admin-url" label={t("gateway.environments.adminUrl")} required error={errors("adminUrl")}>
          <Input value={state.adminUrl} placeholder="http://127.0.0.1:9180"
            onChange={(e) => onChange({ adminUrl: e.target.value })} />
        </FormField>
        <FormField id="wizard-data-plane" label={t("gateway.environments.dataPlaneUrl")}
          hint={t("gateway.environments.dataPlaneUrlHint")} error={errors("dataPlaneUrl")}>
          <Input value={state.dataPlaneUrl} placeholder="https://gateway.example.com"
            onChange={(e) => onChange({ dataPlaneUrl: e.target.value })} />
        </FormField>
        <FormField id="wizard-admin-key" label={t("gateway.environments.adminKey")} required error={errors("adminKey")}>
          <Input type="password" value={state.adminKey} autoComplete="new-password"
            onChange={(e) => onChange({ adminKey: e.target.value })} />
        </FormField>
        <FormField id="wizard-viewer-key" label={t("gateway.environments.viewerKey")} required error={errors("viewerKey")}>
          <Input type="password" value={state.viewerKey} autoComplete="new-password"
            onChange={(e) => onChange({ viewerKey: e.target.value })} />
        </FormField>
        <FormField id="wizard-cert-push" label={t("gateway.registry.form.certificatePush")}
          hint={t("gateway.registry.form.certificatePushHint")}>
          <Switch checked={state.certificatePush}
            onChange={(e) => onChange({ certificatePush: e.target.checked })} />
        </FormField>
        <FormField id="wizard-cardo-auth" label={t("gateway.registry.form.cardoAuthVersion")}
          hint={t("gateway.registry.form.cardoAuthVersionHint")}>
          <Input value={state.cardoAuthVersion} maxLength={50} placeholder="0.1"
            onChange={(e) => onChange({ cardoAuthVersion: e.target.value })} />
        </FormField>
        <FormField id="wizard-later" label={t("gateway.deploymentWizard.laterByAgent")}
          hint={t("gateway.deploymentWizard.laterByAgentHint")} className="f-span-2">
          <Switch checked={state.laterByAgent}
            onChange={(e) => onChange({ laterByAgent: e.target.checked })} />
        </FormField>
      </WorkspaceFields>

      {!state.laterByAgent ? (
        <WorkspaceFields>
          <FormField id="wizard-instance-name" label={t("gateway.instances.form.name")} error={errors("name")}>
            <Input value={state.instanceName} maxLength={100}
              onChange={(e) => onChange({ instanceName: e.target.value })} />
          </FormField>
          <FormField id="wizard-agent-mode" label={t("gateway.instances.form.agentMode")}>
            <Select value={state.agentMode}
              onChange={(e) => onChange({ agentMode: e.target.value as DeploymentWizardState["agentMode"] })}>
              <option value="external">{t("gateway.instances.agentMode.external")}</option>
              <option value="sidecar">{t("gateway.instances.agentMode.sidecar")}</option>
              <option value="none">{t("gateway.instances.agentMode.none")}</option>
            </Select>
          </FormField>
          <FormField id="wizard-metrics-url" label={t("gateway.instances.form.metricsUrl")}
            hint={t("gateway.instances.form.metricsUrlHint")} error={errors("metricsUrl")}>
            <Input value={state.metricsUrl} placeholder="http://127.0.0.1:9091/apisix/prometheus/metrics"
              onChange={(e) => onChange({ metricsUrl: e.target.value })} />
          </FormField>
          <FormField id="wizard-runtime-provider" label={t("gateway.instances.form.runtimeProvider")}>
            <Input value={state.runtimeProvider} placeholder="container.docker"
              onChange={(e) => onChange({ runtimeProvider: e.target.value })} />
          </FormField>
          <FormField id="wizard-runtime-ref" label={t("gateway.instances.form.runtimeResourceRef")}>
            <Input value={state.runtimeResourceRef}
              onChange={(e) => onChange({ runtimeResourceRef: e.target.value })} />
          </FormField>
          <FormField id="wizard-range-start" label={t("gateway.instances.form.rangeStart")} error={errors("streamPortRange")}>
            <Input value={state.streamPortRangeStart} inputMode="numeric" placeholder="9100"
              onChange={(e) => onChange({ streamPortRangeStart: e.target.value })} />
          </FormField>
          <FormField id="wizard-range-end" label={t("gateway.instances.form.rangeEnd")}>
            <Input value={state.streamPortRangeEnd} inputMode="numeric" placeholder="9199"
              onChange={(e) => onChange({ streamPortRangeEnd: e.target.value })} />
          </FormField>
        </WorkspaceFields>
      ) : null}
    </>
  );
}

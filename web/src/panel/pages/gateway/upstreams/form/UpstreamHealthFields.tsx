import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { healthTypesForScheme, type UpstreamFormState } from "./upstreamFormModel";
import { UpstreamPassiveFields } from "./UpstreamPassiveFields";

export function UpstreamHealthFields({ state, patch }: {
  state: UpstreamFormState;
  patch: (value: Partial<UpstreamFormState>) => void;
}) {
  const { t } = useI18n();
  const healthTypes = healthTypesForScheme(state.scheme);
  const showPath = state.healthCheckType !== "tcp";

  return (
    <>
      <h3 className="f-permission-title">{t("gateway.upstreams.form.healthSection")}</h3>
      <div className="f-form-grid">
        <FormField id="gateway-cluster-health-enabled" label={t("gateway.upstreams.form.healthEnabled")}
          className="f-span-2">
          <Checkbox checked={state.healthCheckEnabled} disabled={state.scheme === "udp"}
            onChange={(event) => patch({ healthCheckEnabled: event.target.checked })} />
        </FormField>

        {state.healthCheckEnabled ? (
          <>
            <FormField id="gateway-cluster-health-type" label={t("gateway.upstreams.form.healthType")}>
              <Select value={state.healthCheckType}
                onChange={(event) => patch({ healthCheckType: event.target.value })}>
                {healthTypes.map((type) => <option key={type} value={type}>{type}</option>)}
              </Select>
            </FormField>

            {showPath ? (
              <FormField id="gateway-cluster-health-path" label={t("gateway.upstreams.form.healthPath")}>
                <Input value={state.healthCheckPath}
                  onChange={(event) => patch({ healthCheckPath: event.target.value })} />
              </FormField>
            ) : null}

            <FormField id="gateway-cluster-health-interval" label={t("gateway.upstreams.form.healthInterval")}>
              <Input type="number" min={1} max={3600} value={state.healthCheckInterval}
                onChange={(event) => patch({ healthCheckInterval: Number(event.target.value) })} />
            </FormField>

            <FormField id="gateway-cluster-health-timeout" label={t("gateway.upstreams.form.healthTimeout")}>
              <Input type="number" min={1} max={3600} value={state.healthCheckTimeout}
                onChange={(event) => patch({ healthCheckTimeout: Number(event.target.value) })} />
            </FormField>

            <FormField id="gateway-cluster-health-healthy" label={t("gateway.upstreams.form.healthHealthy")}>
              <Input type="number" min={1} max={254} value={state.healthCheckHealthy}
                onChange={(event) => patch({ healthCheckHealthy: Number(event.target.value) })} />
            </FormField>

            <FormField id="gateway-cluster-health-unhealthy" label={t("gateway.upstreams.form.healthUnhealthy")}>
              <Input type="number" min={1} max={254} value={state.healthCheckUnhealthy}
                onChange={(event) => patch({ healthCheckUnhealthy: Number(event.target.value) })} />
            </FormField>
          </>
        ) : null}

        <UpstreamPassiveFields state={state} patch={patch} />
      </div>

      <h3 className="f-permission-title">{t("gateway.upstreams.form.poolSection")}</h3>
      <div className="f-form-grid">
        <FormField id="gateway-cluster-pool-size" label={t("gateway.upstreams.form.poolSize")}>
          <Input type="number" min={1} max={10000} value={state.keepalivePoolSize}
            onChange={(event) => patch({ keepalivePoolSize: Number(event.target.value) })} />
        </FormField>

        <FormField id="gateway-cluster-pool-idle" label={t("gateway.upstreams.form.poolIdle")}>
          <Input type="number" step="0.5" min={0} max={3600} value={state.keepalivePoolIdleTimeout}
            onChange={(event) => patch({ keepalivePoolIdleTimeout: Number(event.target.value) })} />
        </FormField>

        <FormField id="gateway-cluster-pool-requests" label={t("gateway.upstreams.form.poolRequests")}>
          <Input type="number" min={1} max={1000000} value={state.keepalivePoolRequests}
            onChange={(event) => patch({ keepalivePoolRequests: Number(event.target.value) })} />
        </FormField>

        <FormField id="gateway-cluster-warmup" label={t("gateway.upstreams.form.warmUp")}
          hint={t("gateway.upstreams.form.warmUpHint")}>
          <Checkbox checked={state.warmUpEnabled} disabled={state.lbType !== "roundrobin"}
            onChange={(event) => patch({ warmUpEnabled: event.target.checked })} />
        </FormField>

        {state.warmUpEnabled ? (
          <>
            <FormField id="gateway-cluster-warmup-seconds" label={t("gateway.upstreams.form.warmUpSeconds")}>
              <Input type="number" min={1} max={3600} value={state.warmUpSeconds}
                onChange={(event) => patch({ warmUpSeconds: Number(event.target.value) })} />
            </FormField>

            <FormField id="gateway-cluster-warmup-percent" label={t("gateway.upstreams.form.warmUpPercent")}>
              <Input type="number" min={1} max={100} value={state.warmUpMinWeightPercent}
                onChange={(event) => patch({ warmUpMinWeightPercent: Number(event.target.value) })} />
            </FormField>
          </>
        ) : null}
      </div>
    </>
  );
}

import { Checkbox, FormField, Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { UpstreamFormState } from "./upstreamFormModel";

export function UpstreamPassiveFields({ state, patch }: {
  state: UpstreamFormState;
  patch: (value: Partial<UpstreamFormState>) => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <FormField id="gateway-cluster-passive-enabled" label={t("gateway.upstreams.form.passiveEnabled")}
        hint={t("gateway.upstreams.form.passiveHint")} className="f-span-2">
        <Checkbox checked={state.passiveHealthCheckEnabled} disabled={!state.healthCheckEnabled}
          onChange={(event) => patch({ passiveHealthCheckEnabled: event.target.checked })} />
      </FormField>

      {state.passiveHealthCheckEnabled ? (
        <>
          <FormField id="gateway-cluster-passive-healthy" label={t("gateway.upstreams.form.passiveHealthyStatuses")}
            hint={t("gateway.upstreams.form.statusListHint")}>
            <Input value={state.passiveHealthyHttpStatuses} placeholder="200, 201"
              onChange={(event) => patch({ passiveHealthyHttpStatuses: event.target.value })} />
          </FormField>

          <FormField id="gateway-cluster-passive-unhealthy" label={t("gateway.upstreams.form.passiveUnhealthyStatuses")}
            hint={t("gateway.upstreams.form.statusListHint")}>
            <Input value={state.passiveUnhealthyHttpStatuses} placeholder="429, 500, 503"
              onChange={(event) => patch({ passiveUnhealthyHttpStatuses: event.target.value })} />
          </FormField>

          <FormField id="gateway-cluster-passive-successes" label={t("gateway.upstreams.form.passiveSuccesses")}>
            <Input type="number" min={0} max={254} value={state.passiveHealthySuccesses}
              onChange={(event) => patch({ passiveHealthySuccesses: Number(event.target.value) })} />
          </FormField>

          <FormField id="gateway-cluster-passive-http" label={t("gateway.upstreams.form.passiveHttpFailures")}>
            <Input type="number" min={0} max={254} value={state.passiveUnhealthyHttpFailures}
              onChange={(event) => patch({ passiveUnhealthyHttpFailures: Number(event.target.value) })} />
          </FormField>

          <FormField id="gateway-cluster-passive-tcp" label={t("gateway.upstreams.form.passiveTcpFailures")}>
            <Input type="number" min={0} max={254} value={state.passiveUnhealthyTcpFailures}
              onChange={(event) => patch({ passiveUnhealthyTcpFailures: Number(event.target.value) })} />
          </FormField>

          <FormField id="gateway-cluster-passive-timeouts" label={t("gateway.upstreams.form.passiveTimeouts")}>
            <Input type="number" min={0} max={254} value={state.passiveUnhealthyTimeouts}
              onChange={(event) => patch({ passiveUnhealthyTimeouts: Number(event.target.value) })} />
          </FormField>
        </>
      ) : null}
    </>
  );
}

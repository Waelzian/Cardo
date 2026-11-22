import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import type { UpstreamFormState } from "./upstreamFormModel";

export function UpstreamPassiveFields({
  state,
  patch,
}: {
  state: UpstreamFormState;
  patch: (value: Partial<UpstreamFormState>) => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <div className="field-group span-2">
        <label className="check">
          <input
            type="checkbox"
            checked={state.passiveHealthCheckEnabled}
            disabled={!state.healthCheckEnabled}
            onChange={(event) => patch({ passiveHealthCheckEnabled: event.target.checked })}
          />
          <span>{t("gateway.upstreams.form.passiveEnabled")}</span>
        </label>
        <span className="hint">{t("gateway.upstreams.form.passiveHint")}</span>
      </div>

      {state.passiveHealthCheckEnabled ? (
        <>
          <Field
            label={t("gateway.upstreams.form.passiveHealthyStatuses")}
            htmlFor="gateway-cluster-passive-healthy"
            hint={t("gateway.upstreams.form.statusListHint")}
          >
            <div className="field">
              <input
                id="gateway-cluster-passive-healthy"
                value={state.passiveHealthyHttpStatuses}
                placeholder="200, 201"
                onChange={(event) => patch({ passiveHealthyHttpStatuses: event.target.value })}
              />
            </div>
          </Field>

          <Field
            label={t("gateway.upstreams.form.passiveUnhealthyStatuses")}
            htmlFor="gateway-cluster-passive-unhealthy"
            hint={t("gateway.upstreams.form.statusListHint")}
          >
            <div className="field">
              <input
                id="gateway-cluster-passive-unhealthy"
                value={state.passiveUnhealthyHttpStatuses}
                placeholder="429, 500, 503"
                onChange={(event) => patch({ passiveUnhealthyHttpStatuses: event.target.value })}
              />
            </div>
          </Field>

          <Field label={t("gateway.upstreams.form.passiveSuccesses")} htmlFor="gateway-cluster-passive-successes">
            <div className="field">
              <input
                id="gateway-cluster-passive-successes"
                type="number"
                min={0}
                max={254}
                value={state.passiveHealthySuccesses}
                onChange={(event) => patch({ passiveHealthySuccesses: Number(event.target.value) })}
              />
            </div>
          </Field>

          <Field label={t("gateway.upstreams.form.passiveHttpFailures")} htmlFor="gateway-cluster-passive-http">
            <div className="field">
              <input
                id="gateway-cluster-passive-http"
                type="number"
                min={0}
                max={254}
                value={state.passiveUnhealthyHttpFailures}
                onChange={(event) =>
                  patch({ passiveUnhealthyHttpFailures: Number(event.target.value) })
                }
              />
            </div>
          </Field>

          <Field label={t("gateway.upstreams.form.passiveTcpFailures")} htmlFor="gateway-cluster-passive-tcp">
            <div className="field">
              <input
                id="gateway-cluster-passive-tcp"
                type="number"
                min={0}
                max={254}
                value={state.passiveUnhealthyTcpFailures}
                onChange={(event) =>
                  patch({ passiveUnhealthyTcpFailures: Number(event.target.value) })
                }
              />
            </div>
          </Field>

          <Field label={t("gateway.upstreams.form.passiveTimeouts")} htmlFor="gateway-cluster-passive-timeouts">
            <div className="field">
              <input
                id="gateway-cluster-passive-timeouts"
                type="number"
                min={0}
                max={254}
                value={state.passiveUnhealthyTimeouts}
                onChange={(event) =>
                  patch({ passiveUnhealthyTimeouts: Number(event.target.value) })
                }
              />
            </div>
          </Field>
        </>
      ) : null}
    </>
  );
}

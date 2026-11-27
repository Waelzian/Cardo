import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { healthTypesForScheme, type UpstreamFormState } from "./upstreamFormModel";
import { UpstreamPassiveFields } from "./UpstreamPassiveFields";

export function UpstreamHealthFields({
  state,
  patch,
}: {
  state: UpstreamFormState;
  patch: (value: Partial<UpstreamFormState>) => void;
}) {
  const { t } = useI18n();
  const healthTypes = healthTypesForScheme(state.scheme);
  const showPath = state.healthCheckType !== "tcp";

  return (
    <>
      <h3 className="form-section">{t("gateway.upstreams.form.healthSection")}</h3>

      <div className="form-grid">
        <div className="field-group span-2">
          <label className="check">
            <input
              type="checkbox"
              checked={state.healthCheckEnabled}
              disabled={state.scheme === "udp"}
              onChange={(event) => patch({ healthCheckEnabled: event.target.checked })}
            />
            <span>{t("gateway.upstreams.form.healthEnabled")}</span>
          </label>
        </div>

        {state.healthCheckEnabled ? (
          <>
            <Field label={t("gateway.upstreams.form.healthType")} htmlFor="gateway-cluster-health-type">
              <div className="field">
                <select
                  id="gateway-cluster-health-type"
                  value={state.healthCheckType}
                  onChange={(event) => patch({ healthCheckType: event.target.value })}
                >
                  {healthTypes.map((type) => (
                    <option key={type} value={type}>
                      {type}
                    </option>
                  ))}
                </select>
              </div>
            </Field>

            {showPath ? (
              <Field label={t("gateway.upstreams.form.healthPath")} htmlFor="gateway-cluster-health-path">
                <div className="field">
                  <input
                    id="gateway-cluster-health-path"
                    value={state.healthCheckPath}
                    onChange={(event) => patch({ healthCheckPath: event.target.value })}
                  />
                </div>
              </Field>
            ) : null}

            <Field label={t("gateway.upstreams.form.healthInterval")} htmlFor="gateway-cluster-health-interval">
              <div className="field">
                <input
                  id="gateway-cluster-health-interval"
                  type="number"
                  min={1}
                  max={3600}
                  value={state.healthCheckInterval}
                  onChange={(event) => patch({ healthCheckInterval: Number(event.target.value) })}
                />
              </div>
            </Field>

            <Field label={t("gateway.upstreams.form.healthTimeout")} htmlFor="gateway-cluster-health-timeout">
              <div className="field">
                <input
                  id="gateway-cluster-health-timeout"
                  type="number"
                  min={1}
                  max={3600}
                  value={state.healthCheckTimeout}
                  onChange={(event) => patch({ healthCheckTimeout: Number(event.target.value) })}
                />
              </div>
            </Field>

            <Field label={t("gateway.upstreams.form.healthHealthy")} htmlFor="gateway-cluster-health-healthy">
              <div className="field">
                <input
                  id="gateway-cluster-health-healthy"
                  type="number"
                  min={1}
                  max={254}
                  value={state.healthCheckHealthy}
                  onChange={(event) => patch({ healthCheckHealthy: Number(event.target.value) })}
                />
              </div>
            </Field>

            <Field label={t("gateway.upstreams.form.healthUnhealthy")} htmlFor="gateway-cluster-health-unhealthy">
              <div className="field">
                <input
                  id="gateway-cluster-health-unhealthy"
                  type="number"
                  min={1}
                  max={254}
                  value={state.healthCheckUnhealthy}
                  onChange={(event) => patch({ healthCheckUnhealthy: Number(event.target.value) })}
                />
              </div>
            </Field>
          </>
        ) : null}

        <UpstreamPassiveFields state={state} patch={patch} />
      </div>

      <h3 className="form-section">{t("gateway.upstreams.form.poolSection")}</h3>

      <div className="form-grid">
        <Field label={t("gateway.upstreams.form.poolSize")} htmlFor="gateway-cluster-pool-size">
          <div className="field">
            <input
              id="gateway-cluster-pool-size"
              type="number"
              min={1}
              max={10000}
              value={state.keepalivePoolSize}
              onChange={(event) => patch({ keepalivePoolSize: Number(event.target.value) })}
            />
          </div>
        </Field>

        <Field label={t("gateway.upstreams.form.poolIdle")} htmlFor="gateway-cluster-pool-idle">
          <div className="field">
            <input
              id="gateway-cluster-pool-idle"
              type="number"
              step="0.5"
              min={0}
              max={3600}
              value={state.keepalivePoolIdleTimeout}
              onChange={(event) =>
                patch({ keepalivePoolIdleTimeout: Number(event.target.value) })
              }
            />
          </div>
        </Field>

        <Field label={t("gateway.upstreams.form.poolRequests")} htmlFor="gateway-cluster-pool-requests">
          <div className="field">
            <input
              id="gateway-cluster-pool-requests"
              type="number"
              min={1}
              max={1000000}
              value={state.keepalivePoolRequests}
              onChange={(event) =>
                patch({ keepalivePoolRequests: Number(event.target.value) })
              }
            />
          </div>
        </Field>

        <div className="field-group">
          <label className="check">
            <input
              type="checkbox"
              checked={state.warmUpEnabled}
              disabled={state.lbType !== "roundrobin"}
              onChange={(event) => patch({ warmUpEnabled: event.target.checked })}
            />
            <span>{t("gateway.upstreams.form.warmUp")}</span>
          </label>
          <span className="hint">{t("gateway.upstreams.form.warmUpHint")}</span>
        </div>

        {state.warmUpEnabled ? (
          <>
            <Field label={t("gateway.upstreams.form.warmUpSeconds")} htmlFor="gateway-cluster-warmup-seconds">
              <div className="field">
                <input
                  id="gateway-cluster-warmup-seconds"
                  type="number"
                  min={1}
                  max={3600}
                  value={state.warmUpSeconds}
                  onChange={(event) => patch({ warmUpSeconds: Number(event.target.value) })}
                />
              </div>
            </Field>

            <Field label={t("gateway.upstreams.form.warmUpPercent")} htmlFor="gateway-cluster-warmup-percent">
              <div className="field">
                <input
                  id="gateway-cluster-warmup-percent"
                  type="number"
                  min={1}
                  max={100}
                  value={state.warmUpMinWeightPercent}
                  onChange={(event) =>
                    patch({ warmUpMinWeightPercent: Number(event.target.value) })
                  }
                />
              </div>
            </Field>
          </>
        ) : null}
      </div>
    </>
  );
}

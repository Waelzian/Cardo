import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { useGatewayLabels } from "../../shared/gatewayFormat";
import {
  HASH_ONS,
  LOAD_BALANCERS,
  UPSTREAM_SCHEMES,
  defaultHealthType,
  healthTypesForScheme,
  type UpstreamFormState,
} from "./upstreamFormModel";

export function UpstreamCoreFields({
  state,
  patch,
  nameError,
}: {
  state: UpstreamFormState;
  patch: (value: Partial<UpstreamFormState>) => void;
  nameError: string | null;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();

  return (
    <>
      <h3 className="form-section">{t("gateway.upstreams.form.basics")}</h3>

      <div className="form-grid">
        <Field label={t("common.name")} htmlFor="gateway-cluster-name" error={nameError}>
          <div className="field">
            <input
              id="gateway-cluster-name"
              value={state.name}
              onChange={(event) => patch({ name: event.target.value })}
              autoFocus
            />
          </div>
        </Field>

        <Field label={t("common.description")} htmlFor="gateway-cluster-description">
          <div className="field">
            <input
              id="gateway-cluster-description"
              value={state.description}
              onChange={(event) => patch({ description: event.target.value })}
            />
          </div>
        </Field>

        <Field label={t("gateway.upstreams.form.scheme")} htmlFor="gateway-cluster-scheme">
          <div className="field">
            <select
              id="gateway-cluster-scheme"
              value={state.scheme}
              onChange={(event) => {
                const scheme = event.target.value;
                const allowed = healthTypesForScheme(scheme);
                patch({
                  scheme,
                  healthCheckEnabled: scheme === "udp" ? false : state.healthCheckEnabled,
                  passiveHealthCheckEnabled: scheme === "udp" ? false : state.passiveHealthCheckEnabled,
                  healthCheckType: allowed.includes(state.healthCheckType)
                    ? state.healthCheckType
                    : defaultHealthType(scheme),
                });
              }}
            >
              {UPSTREAM_SCHEMES.map((scheme) => (
                <option key={scheme} value={scheme}>
                  {scheme}
                </option>
              ))}
            </select>
          </div>
        </Field>

        <Field label={t("gateway.upstreams.form.lbType")} htmlFor="gateway-cluster-lb">
          <div className="field">
            <select
              id="gateway-cluster-lb"
              value={state.lbType}
              onChange={(event) =>
                patch({
                  lbType: event.target.value,
                  ...(event.target.value === "roundrobin" ? {} : { warmUpEnabled: false }),
                })
              }
            >
              {LOAD_BALANCERS.map((type) => (
                <option key={type} value={type}>
                  {labels.lbType(type)}
                </option>
              ))}
            </select>
          </div>
        </Field>

        {state.lbType === "chash" ? (
          <>
            <Field
              label={t("gateway.upstreams.form.hashOn")}
              htmlFor="gateway-cluster-hash-on"
            >
              <div className="field">
                <select
                  id="gateway-cluster-hash-on"
                  value={state.hashOn}
                  onChange={(event) => patch({ hashOn: event.target.value })}
                >
                  {HASH_ONS.map((option) => (
                    <option key={option} value={option}>
                      {option}
                    </option>
                  ))}
                </select>
              </div>
            </Field>

            <Field
              label={t("gateway.upstreams.form.hashKey")}
              htmlFor="gateway-cluster-hash-key"
              hint={
                state.hashOn === "consumer"
                  ? t("gateway.upstreams.form.hashConsumerHint")
                  : t("gateway.upstreams.form.hashKeyHint")
              }
            >
              <div className="field">
                <input
                  id="gateway-cluster-hash-key"
                  value={state.hashOn === "consumer" ? "" : state.hashKey}
                  disabled={state.hashOn === "consumer"}
                  onChange={(event) => patch({ hashKey: event.target.value })}
                />
              </div>
            </Field>
          </>
        ) : null}

        <Field label={t("gateway.upstreams.form.passHost")} htmlFor="gateway-cluster-pass-host">
          <div className="field">
            <select
              id="gateway-cluster-pass-host"
              value={state.passHost}
              onChange={(event) => patch({ passHost: event.target.value })}
            >
              <option value="node">{labels.passHost("node")}</option>
              <option value="pass">{labels.passHost("pass")}</option>
              <option value="rewrite">{labels.passHost("rewrite")}</option>
            </select>
          </div>
        </Field>

        {state.passHost === "rewrite" ? (
          <Field label={t("gateway.upstreams.form.upstreamHost")} htmlFor="gateway-cluster-upstream-host">
            <div className="field">
              <input
                id="gateway-cluster-upstream-host"
                value={state.upstreamHost}
                onChange={(event) => patch({ upstreamHost: event.target.value })}
              />
            </div>
          </Field>
        ) : null}

        <Field label={t("gateway.upstreams.form.timeouts")} htmlFor="gateway-cluster-connect">
          <div className="form-inline">
            <div className="field">
              <input
                id="gateway-cluster-connect"
                type="number"
                step="0.001"
                value={state.connectTimeout}
                aria-label={t("gateway.upstreams.form.connect")}
                onChange={(event) => patch({ connectTimeout: Number(event.target.value) })}
              />
            </div>
            <div className="field">
              <input
                type="number"
                step="0.001"
                value={state.sendTimeout}
                aria-label={t("gateway.upstreams.form.send")}
                onChange={(event) => patch({ sendTimeout: Number(event.target.value) })}
              />
            </div>
            <div className="field">
              <input
                type="number"
                step="0.001"
                value={state.readTimeout}
                aria-label={t("gateway.upstreams.form.read")}
                onChange={(event) => patch({ readTimeout: Number(event.target.value) })}
              />
            </div>
          </div>
        </Field>

        <Field label={t("gateway.upstreams.form.retries")} htmlFor="gateway-cluster-retries">
          <div className="field">
            <input
              id="gateway-cluster-retries"
              type="number"
              min={0}
              max={5}
              value={state.retries}
              onChange={(event) => patch({ retries: Number(event.target.value) })}
            />
          </div>
        </Field>

        <Field
          label={t("gateway.upstreams.form.retryTimeout")}
          htmlFor="gateway-cluster-retry-timeout"
          hint={t("gateway.upstreams.form.retryTimeoutHint")}
        >
          <div className="field">
            <input
              id="gateway-cluster-retry-timeout"
              type="number"
              step="0.001"
              min={0}
              max={999.999}
              value={state.retryTimeout}
              onChange={(event) => patch({ retryTimeout: event.target.value })}
            />
          </div>
        </Field>
      </div>
    </>
  );
}

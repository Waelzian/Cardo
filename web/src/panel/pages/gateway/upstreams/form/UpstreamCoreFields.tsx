import { useI18n } from "@/shared/i18n/I18nProvider";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useGatewayLabels } from "../../shared/gatewayFormat";
import {
  HASH_ONS,
  LOAD_BALANCERS,
  UPSTREAM_SCHEMES,
  defaultHealthType,
  healthTypesForScheme,
  type UpstreamFormState,
} from "./upstreamFormModel";

export function UpstreamCoreFields({ state, patch, nameError }: {
  state: UpstreamFormState;
  patch: (value: Partial<UpstreamFormState>) => void;
  nameError: string | null;
}) {
  const { t } = useI18n();
  const labels = useGatewayLabels();

  return (
    <>
      <h3 className="f-permission-title">{t("gateway.upstreams.form.basics")}</h3>
      <div className="f-form-grid">
        <FormField id="gateway-cluster-name" label={t("common.name")} required error={nameError}>
          <Input value={state.name} onChange={(event) => patch({ name: event.target.value })} autoFocus />
        </FormField>

        <FormField id="gateway-cluster-description" label={t("common.description")}>
          <Input value={state.description} onChange={(event) => patch({ description: event.target.value })} />
        </FormField>

        <FormField id="gateway-cluster-scheme" label={t("gateway.upstreams.form.scheme")}>
          <Select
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
            {UPSTREAM_SCHEMES.map((scheme) => <option key={scheme} value={scheme}>{scheme}</option>)}
          </Select>
        </FormField>

        <FormField id="gateway-cluster-lb" label={t("gateway.upstreams.form.lbType")}>
          <Select
            value={state.lbType}
            onChange={(event) => patch({
              lbType: event.target.value,
              ...(event.target.value === "roundrobin" ? {} : { warmUpEnabled: false }),
            })}
          >
            {LOAD_BALANCERS.map((type) => <option key={type} value={type}>{labels.lbType(type)}</option>)}
          </Select>
        </FormField>

        {state.lbType === "chash" ? (
          <>
            <FormField id="gateway-cluster-hash-on" label={t("gateway.upstreams.form.hashOn")}>
              <Select value={state.hashOn} onChange={(event) => patch({ hashOn: event.target.value })}>
                {HASH_ONS.map((option) => <option key={option} value={option}>{option}</option>)}
              </Select>
            </FormField>

            <FormField
              id="gateway-cluster-hash-key"
              label={t("gateway.upstreams.form.hashKey")}
              hint={state.hashOn === "consumer"
                ? t("gateway.upstreams.form.hashConsumerHint")
                : t("gateway.upstreams.form.hashKeyHint")}
            >
              <Input
                value={state.hashOn === "consumer" ? "" : state.hashKey}
                disabled={state.hashOn === "consumer"}
                onChange={(event) => patch({ hashKey: event.target.value })}
              />
            </FormField>
          </>
        ) : null}

        <FormField id="gateway-cluster-pass-host" label={t("gateway.upstreams.form.passHost")}>
          <Select value={state.passHost} onChange={(event) => patch({ passHost: event.target.value })}>
            <option value="node">{labels.passHost("node")}</option>
            <option value="pass">{labels.passHost("pass")}</option>
            <option value="rewrite">{labels.passHost("rewrite")}</option>
          </Select>
        </FormField>

        {state.passHost === "rewrite" ? (
          <FormField id="gateway-cluster-upstream-host" label={t("gateway.upstreams.form.upstreamHost")}>
            <Input value={state.upstreamHost} onChange={(event) => patch({ upstreamHost: event.target.value })} />
          </FormField>
        ) : null}

        <FormField id="gateway-cluster-connect" label={`${t("gateway.upstreams.form.connect")} (s)`}>
          <Input id="gateway-cluster-connect" type="number" step="0.001" value={state.connectTimeout}
            onChange={(event) => patch({ connectTimeout: Number(event.target.value) })} />
        </FormField>

        <FormField id="gateway-cluster-send" label={`${t("gateway.upstreams.form.send")} (s)`}>
          <Input id="gateway-cluster-send" type="number" step="0.001" value={state.sendTimeout}
            onChange={(event) => patch({ sendTimeout: Number(event.target.value) })} />
        </FormField>

        <FormField id="gateway-cluster-read" label={`${t("gateway.upstreams.form.read")} (s)`}>
          <Input id="gateway-cluster-read" type="number" step="0.001" value={state.readTimeout}
            onChange={(event) => patch({ readTimeout: Number(event.target.value) })} />
        </FormField>

        <FormField id="gateway-cluster-retries" label={t("gateway.upstreams.form.retries")}>
          <Input type="number" min={0} max={5} value={state.retries}
            onChange={(event) => patch({ retries: Number(event.target.value) })} />
        </FormField>

        <FormField id="gateway-cluster-retry-timeout" label={t("gateway.upstreams.form.retryTimeout")}
          hint={t("gateway.upstreams.form.retryTimeoutHint")}>
          <Input type="number" step="0.001" min={0} max={999.999} value={state.retryTimeout}
            onChange={(event) => patch({ retryTimeout: event.target.value })} />
        </FormField>
      </div>
    </>
  );
}

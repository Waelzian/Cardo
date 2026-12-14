import type { GatewayCertificateBinding } from "@/shared/api/types";
import { Checkbox, FormField, Select, Textarea } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { UpstreamFormState } from "./upstreamFormModel";

export function UpstreamTlsFields({ state, patch, clientCertificates, hasExistingCa, clientCertInvalid }: {
  state: UpstreamFormState;
  patch: (value: Partial<UpstreamFormState>) => void;
  clientCertificates: GatewayCertificateBinding[];
  hasExistingCa: boolean;
  clientCertInvalid: boolean;
}) {
  const { t } = useI18n();

  return (
    <>
      <h3 className="f-permission-title">{t("gateway.upstreams.form.tlsSection")}</h3>
      <div className="f-form-grid">
        <FormField id="gateway-cluster-tls-verify" label={t("gateway.upstreams.form.tlsVerify")}
          hint={t("gateway.upstreams.form.tlsVerifyHint")}>
          <Select value={state.tlsVerify}
            onChange={(event) => patch({ tlsVerify: event.target.value as UpstreamFormState["tlsVerify"] })}>
            <option value="">{t("gateway.upstreams.form.tlsVerifyDefault")}</option>
            <option value="true">true</option>
            <option value="false">false</option>
          </Select>
        </FormField>

        <FormField id="gateway-cluster-client-cert" label={t("gateway.upstreams.form.clientCert")}
          hint={t("gateway.upstreams.form.clientCertHint")}
          error={clientCertInvalid ? t("gateway.upstreams.form.clientCertInvalid") : undefined}>
          <Select value={state.tlsClientCertBindingId}
            onChange={(event) => patch({ tlsClientCertBindingId: event.target.value })}>
            <option value="">—</option>
            {clientCertificates.map((certificate) => (
              <option key={certificate.id} value={certificate.id}>{certificate.name}</option>
            ))}
          </Select>
        </FormField>

        <FormField id="gateway-cluster-ca" label={t("gateway.upstreams.form.caCerts")} className="f-span-2"
          hint={hasExistingCa
            ? t("gateway.upstreams.form.existingCaHint")
            : t("gateway.upstreams.form.caHint")}
          error={hasExistingCa && !state.clearTlsCa && state.tlsCaCerts.trim().length === 0
            ? t("gateway.upstreams.form.existingCaRequired")
            : undefined}>
          <Textarea rows={4} value={state.tlsCaCerts} placeholder="-----BEGIN CERTIFICATE-----"
            disabled={state.clearTlsCa}
            onChange={(event) => patch({ tlsCaCerts: event.target.value })} />
        </FormField>

        {hasExistingCa ? (
          <FormField id="gateway-cluster-clear-ca" label={t("gateway.upstreams.form.clearCa")} className="f-span-2">
            <Checkbox checked={state.clearTlsCa}
              onChange={(event) => patch({ clearTlsCa: event.target.checked, tlsCaCerts: "" })} />
          </FormField>
        ) : null}
      </div>
    </>
  );
}

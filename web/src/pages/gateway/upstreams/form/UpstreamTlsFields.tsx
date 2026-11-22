import type { GatewayCertificate } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import type { UpstreamFormState } from "./upstreamFormModel";

export function UpstreamTlsFields({
  state,
  patch,
  clientCertificates,
  hasExistingCa,
  clientCertInvalid,
}: {
  state: UpstreamFormState;
  patch: (value: Partial<UpstreamFormState>) => void;
  clientCertificates: GatewayCertificate[];
  hasExistingCa: boolean;
  clientCertInvalid: boolean;
}) {
  const { t } = useI18n();

  return (
    <>
      <h3 className="form-section">{t("gateway.upstreams.form.tlsSection")}</h3>

      <div className="form-grid">
        <Field
          label={t("gateway.upstreams.form.tlsVerify")}
          htmlFor="gateway-cluster-tls-verify"
          hint={t("gateway.upstreams.form.tlsVerifyHint")}
        >
          <div className="field">
            <select
              id="gateway-cluster-tls-verify"
              value={state.tlsVerify}
              onChange={(event) =>
                patch({ tlsVerify: event.target.value as UpstreamFormState["tlsVerify"] })
              }
            >
              <option value="">{t("gateway.upstreams.form.tlsVerifyDefault")}</option>
              <option value="true">true</option>
              <option value="false">false</option>
            </select>
          </div>
        </Field>

        <Field
          label={t("gateway.upstreams.form.clientCert")}
          htmlFor="gateway-cluster-client-cert"
          hint={t("gateway.upstreams.form.clientCertHint")}
          error={clientCertInvalid ? t("gateway.upstreams.form.clientCertInvalid") : null}
        >
          <div className="field">
            <select
              id="gateway-cluster-client-cert"
              value={state.tlsClientCertId}
              onChange={(event) => patch({ tlsClientCertId: event.target.value })}
            >
              <option value="">—</option>
              {clientCertificates.map((certificate) => (
                <option key={certificate.id} value={certificate.id}>
                  {certificate.name}
                </option>
              ))}
            </select>
          </div>
        </Field>

        <Field
          className="span-2"
          label={t("gateway.upstreams.form.caCerts")}
          htmlFor="gateway-cluster-ca"
          hint={
            hasExistingCa
              ? t("gateway.upstreams.form.existingCaHint")
              : t("gateway.upstreams.form.caHint")
          }
          error={
            hasExistingCa && !state.clearTlsCa && state.tlsCaCerts.trim().length === 0
              ? t("gateway.upstreams.form.existingCaRequired")
              : null
          }
        >
          <div className="field field-area">
            <textarea
              id="gateway-cluster-ca"
              rows={4}
              value={state.tlsCaCerts}
              placeholder="-----BEGIN CERTIFICATE-----"
              disabled={state.clearTlsCa}
              onChange={(event) => patch({ tlsCaCerts: event.target.value })}
            />
          </div>
        </Field>

        {hasExistingCa ? (
          <div className="field-group span-2">
            <label className="check">
              <input
                type="checkbox"
                checked={state.clearTlsCa}
                onChange={(event) => patch({ clearTlsCa: event.target.checked, tlsCaCerts: "" })}
              />
              <span>{t("gateway.upstreams.form.clearCa")}</span>
            </label>
          </div>
        ) : null}
      </div>
    </>
  );
}

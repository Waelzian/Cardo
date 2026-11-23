import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

const PROTOCOLS = ["TLSv1.1", "TLSv1.2", "TLSv1.3"];

export function CertificateMetaFields({
  name,
  source,
  allowAcme,
  sourceLocked,
  usage,
  usageLocked,
  snis,
  protocols,
  nameError,
  sniInvalid,
  onName,
  onSource,
  onUsage,
  onSnis,
  onProtocols,
}: {
  name: string;
  source: string;
  allowAcme: boolean;
  sourceLocked: boolean;
  usage: string;
  usageLocked: boolean;
  snis: string;
  protocols: string[];
  nameError: string | null;
  sniInvalid: boolean;
  onName: (value: string) => void;
  onSource: (value: string) => void;
  onUsage: (value: string) => void;
  onSnis: (value: string) => void;
  onProtocols: (value: string[]) => void;
}) {
  const { t } = useI18n();
  const acme = source === "acme";

  return (
    <>
      <Field label={t("common.name")} htmlFor="gateway-cert-name" error={nameError}>
        <div className="field">
          <input
            id="gateway-cert-name"
            value={name}
            onChange={(event) => onName(event.target.value)}
            autoFocus
          />
        </div>
      </Field>

      <Field label={t("gateway.certificates.form.source")} htmlFor="gateway-cert-source">
        <div className="field">
          <select
            id="gateway-cert-source"
            value={source}
            disabled={sourceLocked}
            onChange={(event) => onSource(event.target.value)}
          >
            <option value="manual">{t("gateway.certificates.source.manual")}</option>
            {allowAcme ? (
              <option value="acme">{t("gateway.certificates.source.acme")}</option>
            ) : null}
          </select>
        </div>
      </Field>

      <Field
        label={t("gateway.certificates.form.usage")}
        htmlFor="gateway-cert-usage"
        hint={acme ? t("gateway.certificates.form.acmeUsageHint") : undefined}
      >
        <div className="field">
          <select
            id="gateway-cert-usage"
            value={acme ? "server" : usage}
            disabled={usageLocked || acme}
            onChange={(event) => onUsage(event.target.value)}
          >
            <option value="server">{t("gateway.certificates.usage.server")}</option>
            {!acme ? (
              <option value="client">{t("gateway.certificates.usage.client")}</option>
            ) : null}
          </select>
        </div>
      </Field>

      {!acme && usage === "server" ? (
        <Field
          label="SNI"
          htmlFor="gateway-cert-snis"
          hint={t("gateway.certificates.form.sniHint")}
          error={sniInvalid ? t("gateway.certificates.form.sniRequired") : null}
        >
          <div className="field">
            <input
              id="gateway-cert-snis"
              value={snis}
              onChange={(event) => onSnis(event.target.value)}
              placeholder="api.example.com, *.example.com"
            />
          </div>
        </Field>
      ) : null}

      {!acme && usage === "client" ? (
        <p className="hint span-2">{t("gateway.certificates.form.clientHint")}</p>
      ) : null}

      <Field label={t("gateway.certificates.form.protocols")} htmlFor="gateway-cert-protocols">
        <div className="check-group" id="gateway-cert-protocols">
          {PROTOCOLS.map((protocol) => (
            <label className="check" key={protocol}>
              <input
                type="checkbox"
                checked={protocols.includes(protocol)}
                onChange={(event) =>
                  onProtocols(
                    event.target.checked
                      ? [...new Set([...protocols, protocol])]
                      : protocols.filter((item) => item !== protocol),
                  )
                }
              />
              <span>{protocol}</span>
            </label>
          ))}
        </div>
      </Field>
    </>
  );
}

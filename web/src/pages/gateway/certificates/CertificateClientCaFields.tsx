import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

export function CertificateClientCaFields({
  hasExistingCa,
  clientCa,
  clearClientCa,
  clientDepth,
  clientCaInvalid,
  existingCaPending,
  onClientCa,
  onClear,
  onDepth,
}: {
  hasExistingCa: boolean;
  clientCa: string;
  clearClientCa: boolean;
  clientDepth: number;
  clientCaInvalid: boolean;
  existingCaPending: boolean;
  onClientCa: (value: string) => void;
  onClear: (value: boolean) => void;
  onDepth: (value: number) => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <Field
        className="span-2"
        label={t("gateway.certificates.form.clientCa")}
        htmlFor="gateway-cert-client-ca"
        hint={
          hasExistingCa
            ? t("gateway.certificates.form.existingClientCa")
            : t("gateway.certificates.form.clientCaHint")
        }
        error={
          clientCaInvalid
            ? t("gateway.certificates.form.clientCaInvalid")
            : existingCaPending
              ? t("gateway.certificates.form.existingClientCaRequired")
              : null
        }
      >
        <div className="field field-area">
          <textarea
            id="gateway-cert-client-ca"
            rows={3}
            value={clientCa}
            spellCheck={false}
            disabled={clearClientCa}
            placeholder="-----BEGIN CERTIFICATE-----"
            onChange={(event) => onClientCa(event.target.value)}
          />
        </div>
      </Field>

      {hasExistingCa ? (
        <div className="field-group span-2">
          <label className="check">
            <input
              type="checkbox"
              checked={clearClientCa}
              onChange={(event) => onClear(event.target.checked)}
            />
            <span>{t("gateway.certificates.form.clearClientCa")}</span>
          </label>
        </div>
      ) : null}

      {clientCa.trim() && !clearClientCa ? (
        <Field label={t("gateway.certificates.form.clientDepth")} htmlFor="gateway-cert-client-depth">
          <div className="field">
            <input
              id="gateway-cert-client-depth"
              type="number"
              min={0}
              max={16}
              value={clientDepth}
              onChange={(event) => onDepth(Number(event.target.value))}
            />
          </div>
        </Field>
      ) : null}
    </>
  );
}

import { Checkbox, FormField, Input, Textarea } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./CertificateForm.css";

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
      <FormField
        className="f-span-2"
        id="gateway-cert-client-ca"
        label={t("gateway.certificates.form.clientCa")}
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
              : undefined
        }
      >
        <Textarea
          className="f-control--code"
          rows={3}
          value={clientCa}
          spellCheck={false}
          disabled={clearClientCa}
          placeholder="-----BEGIN CERTIFICATE-----"
          onChange={(event) => onClientCa(event.target.value)}
        />
      </FormField>

      {hasExistingCa ? (
        <div className="f-span-2">
          <label className="f-check-option">
            <Checkbox
              checked={clearClientCa}
              onChange={(event) => onClear(event.target.checked)}
            />
            <span>{t("gateway.certificates.form.clearClientCa")}</span>
          </label>
        </div>
      ) : null}

      {clientCa.trim() && !clearClientCa ? (
        <FormField
          id="gateway-cert-client-depth"
          label={t("gateway.certificates.form.clientDepth")}
        >
          <Input
            type="number"
            min={0}
            max={16}
            value={clientDepth}
            onChange={(event) => onDepth(Number(event.target.value))}
          />
        </FormField>
      ) : null}
    </>
  );
}

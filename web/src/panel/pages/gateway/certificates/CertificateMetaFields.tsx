import { useI18n } from "@/shared/i18n/I18nProvider";
import { CheckboxGroup, Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import "./CertificateForm.css";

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
      <FormField id="gateway-cert-name" label={t("common.name")} error={nameError}>
        <Input
          value={name}
          onChange={(event) => onName(event.target.value)}
          autoFocus
          maxLength={128}
        />
      </FormField>

      <FormField id="gateway-cert-source" label={t("gateway.certificates.form.source")}>
        <Select
          value={source}
          disabled={sourceLocked}
          onChange={(event) => onSource(event.target.value)}
        >
          <option value="manual">{t("gateway.certificates.source.manual")}</option>
          {allowAcme ? (
            <option value="acme">{t("gateway.certificates.source.acme")}</option>
          ) : null}
        </Select>
      </FormField>

      <FormField
        id="gateway-cert-usage"
        label={t("gateway.certificates.form.usage")}
        hint={acme ? t("gateway.certificates.form.acmeUsageHint") : undefined}
      >
        <Select
          value={acme ? "server" : usage}
          disabled={usageLocked || acme}
          onChange={(event) => onUsage(event.target.value)}
        >
          <option value="server">{t("gateway.certificates.usage.server")}</option>
          {!acme ? (
            <option value="client">{t("gateway.certificates.usage.client")}</option>
          ) : null}
        </Select>
      </FormField>

      {!acme && usage === "server" ? (
        <FormField
          id="gateway-cert-snis"
          label="SNI"
          hint={t("gateway.certificates.form.sniHint")}
          error={sniInvalid ? t("gateway.certificates.form.sniRequired") : undefined}
        >
          <Input
            value={snis}
            onChange={(event) => onSnis(event.target.value)}
            placeholder="api.example.com, *.example.com"
          />
        </FormField>
      ) : null}

      {!acme && usage === "client" ? (
        <p className="f-field__hint f-span-2">{t("gateway.certificates.form.clientHint")}</p>
      ) : null}

      <CheckboxGroup legend={t("gateway.certificates.form.protocols")}>
        {PROTOCOLS.map((protocol) => (
          <label className="f-check-option" key={protocol}>
            <Checkbox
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
      </CheckboxGroup>
    </>
  );
}

import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { certificateIssuersApi, errorMessage, fieldError } from "@/panel/api";
import type { CertificateIssuer } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { isValidCustomAcmeDirectory } from "@/shared/lib/listInput";
import {
  buildProviderCredentials,
  credentialsInvalid,
  emptyIssuerCredentials,
  IssuerCredentialFields,
  type IssuerCredentialState,
} from "./IssuerCredentialFields";

const PRESET_DIRECTORIES = ["letsencrypt-staging", "letsencrypt-production"];
type DirectoryMode = "letsencrypt-staging" | "letsencrypt-production" | "custom";

export function CertificateIssuerFormDialog({ issuer, onClose, onSaved }: {
  issuer: CertificateIssuer | null;
  onClose: () => void;
  onSaved: (issuer: CertificateIssuer) => void;
}) {
  const { t } = useI18n();
  const { notify } = useToast();
  const initialMode: DirectoryMode =
    issuer && !PRESET_DIRECTORIES.includes(issuer.acmeDirectory)
      ? "custom"
      : ((issuer?.acmeDirectory as DirectoryMode | undefined) ?? "letsencrypt-staging");
  const [name, setName] = useState(issuer?.name ?? "");
  const [provider, setProvider] = useState(issuer?.provider ?? "cloudflare");
  const [directoryMode, setDirectoryMode] = useState<DirectoryMode>(initialMode);
  const [customDirectory, setCustomDirectory] = useState(
    initialMode === "custom" ? (issuer?.acmeDirectory ?? "https://localhost:14000/dir") : "",
  );
  const [accountEmail, setAccountEmail] = useState(issuer?.accountEmail ?? "");
  const [renewalLeadDays, setRenewalLeadDays] = useState(issuer?.renewalLeadDays ?? 30);
  const [enabled, setEnabled] = useState(issuer?.enabled ?? true);
  const [credentials, setCredentials] = useState<IssuerCredentialState>(emptyIssuerCredentials);
  const [error, setError] = useState<unknown>(null);

  const directory = directoryMode === "custom" ? customDirectory.trim() : directoryMode;
  const directoryInvalid = directoryMode === "custom" && !isValidCustomAcmeDirectory(customDirectory);
  const emailValid = accountEmail.includes("@")
    && !accountEmail.trim().startsWith("@")
    && !accountEmail.trim().endsWith("@");
  const credentialsRequired = provider !== "http01"
    && (!issuer || issuer.provider !== provider || !issuer.hasCredentials);
  const credentialsMissing = credentialsInvalid(provider, credentials, credentialsRequired);

  const mutation = useMutation({
    mutationFn: () => {
      const payload = {
        name: name.trim(),
        provider,
        acmeDirectory: directory,
        accountEmail: accountEmail.trim(),
        renewalLeadDays,
        enabled,
        providerCredentials: buildProviderCredentials(provider, credentials),
      };
      return issuer
        ? certificateIssuersApi.update(issuer.id, { ...payload, version: issuer.version ?? "" })
        : certificateIssuersApi.create(payload);
    },
    onSuccess: (saved) => {
      notify("success", t(issuer
        ? "settings.certificateIssuers.updated"
        : "settings.certificateIssuers.created"));
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={t(issuer ? "settings.certificateIssuers.formEdit" : "settings.certificateIssuers.formCreate")}
      wide
      onClose={onClose}
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button
            variant="primary"
            onClick={() => mutation.mutate()}
            busy={mutation.isPending}
            disabled={!name.trim() || !emailValid || directoryInvalid
              || renewalLeadDays < 7 || renewalLeadDays > 60 || credentialsMissing}
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField id="issuer-name" label={t("common.name")} required error={fieldError(error, "name")}>
          <Input value={name} onChange={(event) => setName(event.target.value)} autoFocus />
        </FormField>

        <FormField id="issuer-provider" label={t("settings.certificateIssuers.provider")}>
          <Select
            value={provider}
            onChange={(event) => {
              setProvider(event.target.value);
              setCredentials(emptyIssuerCredentials());
            }}
          >
            <option value="cloudflare">{t("settings.certificateIssuers.provider.cloudflare")}</option>
            <option value="aliyun">{t("settings.certificateIssuers.provider.aliyun")}</option>
            <option value="dnspod">{t("settings.certificateIssuers.provider.dnspod")}</option>
            <option value="route53">{t("settings.certificateIssuers.provider.route53")}</option>
            <option value="webhook">{t("settings.certificateIssuers.provider.webhook")}</option>
            <option value="http01">{t("settings.certificateIssuers.provider.http01")}</option>
          </Select>
        </FormField>

        <FormField id="issuer-directory" label={t("settings.certificateIssuers.directory")}
          error={directoryInvalid ? t("settings.certificateIssuers.directoryInvalid") : undefined}>
          <Select value={directoryMode} onChange={(event) => setDirectoryMode(event.target.value as DirectoryMode)}>
            <option value="letsencrypt-staging">{t("settings.certificateIssuers.directoryStaging")}</option>
            <option value="letsencrypt-production">{t("settings.certificateIssuers.directoryProduction")}</option>
            <option value="custom">{t("settings.certificateIssuers.directoryCustom")}</option>
          </Select>
        </FormField>

        {directoryMode === "custom" ? (
          <FormField id="issuer-custom-directory" label={t("settings.certificateIssuers.customDirectory")}
            hint={t("settings.certificateIssuers.customDirectoryHint")}>
            <Input value={customDirectory} onChange={(event) => setCustomDirectory(event.target.value)}
              placeholder="https://localhost:14000/dir" />
          </FormField>
        ) : null}

        <FormField id="issuer-email" label={t("settings.certificateIssuers.accountEmail")} required
          error={emailValid ? undefined : t("settings.certificateIssuers.emailInvalid")}>
          <Input type="email" value={accountEmail} onChange={(event) => setAccountEmail(event.target.value)} />
        </FormField>

        <FormField id="issuer-relead" label={t("settings.certificateIssuers.renewalLeadDays")}
          hint={t("settings.certificateIssuers.renewalLeadDaysHint")}>
          <Input type="number" min={7} max={60} value={renewalLeadDays}
            onChange={(event) => setRenewalLeadDays(Number(event.target.value))} />
        </FormField>

        <FormField id="issuer-enabled" label={t("settings.certificateIssuers.enabled")}
          hint={t("settings.certificateIssuers.enabledHint")} className="f-span-2">
          <Checkbox checked={enabled} onChange={(event) => setEnabled(event.target.checked)} />
        </FormField>

        <IssuerCredentialFields
          provider={provider}
          value={credentials}
          onChange={setCredentials}
          existing={Boolean(issuer?.hasCredentials) && issuer?.provider === provider}
          required={credentialsRequired}
        />

        {credentialsMissing ? (
          <p className="f-field__error f-span-2" role="alert">
            {t("settings.certificateIssuers.credentialsRequired")}
          </p>
        ) : null}
      </div>

      {error && !fieldError(error, "name") ? (
        <p className="f-form-error" role="alert">{errorMessage(error)}</p>
      ) : null}
    </Modal>
  );
}

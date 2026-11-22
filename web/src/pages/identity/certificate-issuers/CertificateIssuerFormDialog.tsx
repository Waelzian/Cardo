import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { certificateIssuersApi, errorMessage, fieldError } from "@/api";
import type { CertificateIssuer } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import {
  buildProviderCredentials,
  credentialsInvalid,
  emptyIssuerCredentials,
  IssuerCredentialFields,
  type IssuerCredentialState,
} from "./IssuerCredentialFields";

const PRESET_DIRECTORIES = ["letsencrypt-staging", "letsencrypt-production"];
type DirectoryMode = "letsencrypt-staging" | "letsencrypt-production" | "custom";
export function CertificateIssuerFormDialog({
  issuer,
  onClose,
  onSaved,
}: {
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
  const directory =
    directoryMode === "custom" ? customDirectory.trim() : directoryMode;
  const directoryInvalid =
    directoryMode === "custom"
    && !/^https?:\/\//i.test(customDirectory.trim());
  const emailValid =
    accountEmail.includes("@")
    && !accountEmail.trim().startsWith("@")
    && !accountEmail.trim().endsWith("@");
  const credentialsRequired =
    !issuer || issuer.provider !== provider || !issuer.hasCredentials;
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
        ? certificateIssuersApi.update(issuer.id, {
            ...payload,
            version: issuer.version ?? "",
          })
        : certificateIssuersApi.create(payload);
    },
    onSuccess: (saved) => {
      notify(
        "success",
        t(
          issuer
            ? "settings.certificateIssuers.updated"
            : "settings.certificateIssuers.created",
        ),
      );
      onSaved(saved);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });
  return (
    <Modal
      title={t(
        issuer
          ? "settings.certificateIssuers.formEdit"
          : "settings.certificateIssuers.formCreate",
      )}
      wide
      onClose={onClose}
      footer={
        <>
          <button type="button" className="btn" onClick={onClose}>
            {t("common.cancel")}
          </button>
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => mutation.mutate()}
            disabled={
              mutation.isPending
              || !name.trim()
              || !emailValid
              || directoryInvalid
              || renewalLeadDays < 7
              || renewalLeadDays > 60
              || credentialsMissing
            }
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field
          label={t("common.name")}
          htmlFor="issuer-name"
          error={fieldError(error, "name")}
        >
          <div className="field">
            <input
              id="issuer-name"
              value={name}
              onChange={(event) => setName(event.target.value)}
              autoFocus
            />
          </div>
        </Field>
        <Field label={t("settings.certificateIssuers.provider")} htmlFor="issuer-provider">
          <div className="field">
            <select
              id="issuer-provider"
              value={provider}
              onChange={(event) => {
                setProvider(event.target.value);
                setCredentials(emptyIssuerCredentials());
              }}
            >
              <option value="cloudflare">cloudflare</option>
              <option value="aliyun">aliyun</option>
            </select>
          </div>
        </Field>

        <Field
          label={t("settings.certificateIssuers.directory")}
          htmlFor="issuer-directory"
          error={directoryInvalid ? t("settings.certificateIssuers.directoryInvalid") : null}
        >
          <div className="field">
            <select
              id="issuer-directory"
              value={directoryMode}
              onChange={(event) => setDirectoryMode(event.target.value as DirectoryMode)}
            >
              <option value="letsencrypt-staging">
                {t("settings.certificateIssuers.directoryStaging")}
              </option>
              <option value="letsencrypt-production">
                {t("settings.certificateIssuers.directoryProduction")}
              </option>
              <option value="custom">{t("settings.certificateIssuers.directoryCustom")}</option>
            </select>
          </div>
        </Field>

        {directoryMode === "custom" ? (
          <Field
            label={t("settings.certificateIssuers.customDirectory")}
            htmlFor="issuer-custom-directory"
            hint={t("settings.certificateIssuers.customDirectoryHint")}
          >
            <div className="field">
              <input
                id="issuer-custom-directory"
                value={customDirectory}
                onChange={(event) => setCustomDirectory(event.target.value)}
                placeholder="https://localhost:14000/dir"
              />
            </div>
          </Field>
        ) : null}
        <Field
          label={t("settings.certificateIssuers.accountEmail")}
          htmlFor="issuer-email"
          error={emailValid ? null : t("settings.certificateIssuers.emailInvalid")}
        >
          <div className="field">
            <input
              id="issuer-email"
              type="email"
              value={accountEmail}
              onChange={(event) => setAccountEmail(event.target.value)}
            />
          </div>
        </Field>
        <Field
          label={t("settings.certificateIssuers.renewalLeadDays")}
          htmlFor="issuer-relead"
          hint={t("settings.certificateIssuers.renewalLeadDaysHint")}
        >
          <div className="field">
            <input
              id="issuer-relead"
              type="number"
              min={7}
              max={60}
              value={renewalLeadDays}
              onChange={(event) => setRenewalLeadDays(Number(event.target.value))}
            />
          </div>
        </Field>
        <div className="field-group span-2">
          <label className="check">
            <input
              type="checkbox"
              checked={enabled}
              onChange={(event) => setEnabled(event.target.checked)}
            />
            <span>{t("settings.certificateIssuers.enabled")}</span>
          </label>
          <span className="hint">{t("settings.certificateIssuers.enabledHint")}</span>
        </div>
      </div>
      <div className="form-grid">
        <IssuerCredentialFields
          provider={provider}
          value={credentials}
          onChange={setCredentials}
          existing={Boolean(issuer?.hasCredentials) && issuer?.provider === provider}
          required={credentialsRequired}
        />
        {credentialsMissing ? (
          <p className="hint span-2" role="alert">
            {t("settings.certificateIssuers.credentialsRequired")}
          </p>
        ) : null}
      </div>
    </Modal>
  );
}
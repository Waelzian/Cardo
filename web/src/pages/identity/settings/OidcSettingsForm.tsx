import { useMutation } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, fieldError, settingsApi } from "@/api";
import type { OidcSettings, UpdateOidcSettings } from "@/api/types";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";

type Props = {
  data: OidcSettings;
  canWrite: boolean;
};

export function OidcSettingsForm({ data, canWrite }: Props) {
  const { t } = useI18n();
  const { notify } = useToast();
  const [form, setForm] = useState<UpdateOidcSettings>(toPayload(data));
  const [error, setError] = useState<unknown>(null);

  useEffect(() => {
    setForm(toPayload(data));
  }, [data]);

  const save = useMutation({
    mutationFn: () => settingsApi.updateOidc(form),
    onSuccess: () => {
      notify("success", t("settings.saved"));
      setError(null);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  function update(key: keyof UpdateOidcSettings, value: number) {
    setForm((current) => ({ ...current, [key]: value }));
  }

  const field = (key: keyof UpdateOidcSettings, label: MessageKey) => (
    <div className="field-group" key={key}>
      <label htmlFor={`oidc-${key}`}>{t(label)}</label>
      <div className="field">
        <input
          id={`oidc-${key}`}
          type="number"
          min={1}
          value={form[key]}
          disabled={!canWrite}
          onChange={(event) => update(key, Number(event.target.value))}
        />
      </div>
      {fieldError(error, key) ? <span className="field-error">{fieldError(error, key)}</span> : null}
    </div>
  );

  return (
    <div className="stack">
      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.oidcLifetimes")}</h2>
          </div>
        </header>
        <div className="section-body form-grid">
          {field("accessTokenLifetimeSeconds", "settings.accessTokenLifetime")}
          {field("idTokenLifetimeSeconds", "settings.idTokenLifetime")}
          {field("refreshTokenLifetimeDays", "settings.refreshTokenLifetime")}
          {field("authorizationCodeLifetimeSeconds", "settings.authorizationCodeLifetime")}
          {field("deviceCodeLifetimeSeconds", "settings.deviceCodeLifetime")}
          {field("devicePollIntervalSeconds", "settings.devicePollInterval")}
          {field("internalTokenLifetimeSeconds", "settings.internalTokenLifetime")}
          {field("internalTokenGroupsLimit", "settings.internalTokenGroupsLimit")}
        </div>
      </section>

      <section className="section">
        <header className="section-head">
          <div>
            <h2>{t("settings.limits")}</h2>
          </div>
        </header>
        <div className="section-body">
          <dl className="meta-grid">
            <div>
              <dt>{t("settings.maxAccessTokenLifetime")}</dt>
              <dd className="tnum">{data.maxAccessTokenLifetimeSeconds}</dd>
            </div>
            <div>
              <dt>{t("settings.maxIdTokenLifetime")}</dt>
              <dd className="tnum">{data.maxIdTokenLifetimeSeconds}</dd>
            </div>
            <div>
              <dt>{t("settings.maxRefreshTokenLifetime")}</dt>
              <dd className="tnum">{data.maxRefreshTokenLifetimeDays}</dd>
            </div>
          </dl>
        </div>
      </section>

      {error ? (
        <div className="notice notice--error" role="alert">
          {errorMessage(error)}
        </div>
      ) : null}

      {canWrite ? (
        <div className="form-actions">
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => save.mutate()}
            disabled={save.isPending}
          >
            {save.isPending ? t("common.saving") : t("settings.saveOidc")}
          </button>
        </div>
      ) : null}
    </div>
  );
}

function toPayload(data: OidcSettings): UpdateOidcSettings {
  return {
    accessTokenLifetimeSeconds: data.accessTokenLifetimeSeconds,
    idTokenLifetimeSeconds: data.idTokenLifetimeSeconds,
    refreshTokenLifetimeDays: data.refreshTokenLifetimeDays,
    authorizationCodeLifetimeSeconds: data.authorizationCodeLifetimeSeconds,
    deviceCodeLifetimeSeconds: data.deviceCodeLifetimeSeconds,
    devicePollIntervalSeconds: data.devicePollIntervalSeconds,
    internalTokenLifetimeSeconds: data.internalTokenLifetimeSeconds,
    internalTokenGroupsLimit: data.internalTokenGroupsLimit,
  };
}

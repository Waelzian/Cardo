import { useMutation } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { errorMessage, fieldError, settingsApi } from "@/panel/api";
import type { OidcSettings, UpdateOidcSettings } from "@/shared/api/types";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";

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
    <FormField id={`oidc-${key}`} label={t(label)} error={fieldError(error, key)} key={key}>
      <Input
        type="number"
        min={1}
        value={form[key]}
        disabled={!canWrite}
        onChange={(event) => update(key, Number(event.target.value))}
      />
    </FormField>
  );

  return (
    <div>
      <WorkspaceSection title={t("settings.oidcLifetimes")}>
        <div className="f-form-grid">
          {field("accessTokenLifetimeSeconds", "settings.accessTokenLifetime")}
          {field("idTokenLifetimeSeconds", "settings.idTokenLifetime")}
          {field("refreshTokenLifetimeDays", "settings.refreshTokenLifetime")}
          {field("authorizationCodeLifetimeSeconds", "settings.authorizationCodeLifetime")}
          {field("deviceCodeLifetimeSeconds", "settings.deviceCodeLifetime")}
          {field("devicePollIntervalSeconds", "settings.devicePollInterval")}
          {field("internalTokenLifetimeSeconds", "settings.internalTokenLifetime")}
          {field("internalTokenGroupsLimit", "settings.internalTokenGroupsLimit")}
        </div>
      </WorkspaceSection>

      <WorkspaceSection title={t("settings.limits")}>
        <dl className="f-meta">
          <div><dt>{t("settings.maxAccessTokenLifetime")}</dt><dd>{data.maxAccessTokenLifetimeSeconds}</dd></div>
          <div><dt>{t("settings.maxIdTokenLifetime")}</dt><dd>{data.maxIdTokenLifetimeSeconds}</dd></div>
          <div><dt>{t("settings.maxRefreshTokenLifetime")}</dt><dd>{data.maxRefreshTokenLifetimeDays}</dd></div>
        </dl>
      </WorkspaceSection>

      {error ? <p className="f-form-error" role="alert">{errorMessage(error)}</p> : null}

      {canWrite ? (
        <div className="f-workspace-footer">
          <div className="f-workspace-actions">
            <Button variant="primary" onClick={() => save.mutate()} busy={save.isPending}>
              {save.isPending ? t("common.saving") : t("settings.saveOidc")}
            </Button>
          </div>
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

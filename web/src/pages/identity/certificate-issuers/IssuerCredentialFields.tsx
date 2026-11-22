import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

export type IssuerCredentialState = {
  apiToken: string;
  accessKeyId: string;
  accessKeySecret: string;
  endpoint: string;
};

export function emptyIssuerCredentials(): IssuerCredentialState {
  return { apiToken: "", accessKeyId: "", accessKeySecret: "", endpoint: "" };
}

export function hasCredentialInput(state: IssuerCredentialState): boolean {
  return Boolean(
    state.apiToken.trim()
    || state.accessKeyId.trim()
    || state.accessKeySecret.trim()
    || state.endpoint.trim(),
  );
}

export function buildProviderCredentials(
  provider: string,
  state: IssuerCredentialState,
): Record<string, string> | null {
  if (!hasCredentialInput(state)) {
    return null;
  }

  const result: Record<string, string> = {};

  if (provider === "cloudflare") {
    if (state.apiToken.trim()) {
      result.apiToken = state.apiToken.trim();
    }
  } else {
    if (state.accessKeyId.trim()) {
      result.accessKeyId = state.accessKeyId.trim();
    }

    if (state.accessKeySecret.trim()) {
      result.accessKeySecret = state.accessKeySecret.trim();
    }
  }

  if (state.endpoint.trim()) {
    result.endpoint = state.endpoint.trim();
  }

  return result;
}

export function credentialsInvalid(
  provider: string,
  state: IssuerCredentialState,
  required: boolean,
): boolean {
  if (!required && !hasCredentialInput(state)) {
    return false;
  }

  if (provider === "cloudflare") {
    return !state.apiToken.trim();
  }

  return !state.accessKeyId.trim() || !state.accessKeySecret.trim();
}

export function IssuerCredentialFields({
  provider,
  value,
  onChange,
  existing,
  required,
}: {
  provider: string;
  value: IssuerCredentialState;
  onChange: (value: IssuerCredentialState) => void;
  existing: boolean;
  required: boolean;
}) {
  const { t } = useI18n();
  const patch = (next: Partial<IssuerCredentialState>) => onChange({ ...value, ...next });

  return (
    <>
      <h3 className="form-section span-2">{t("settings.certificateIssuers.credentials")}</h3>
      <p className="hint span-2">
        {existing
          ? t("settings.certificateIssuers.credentialsKeepHint")
          : t("settings.certificateIssuers.credentialsNewHint")}
      </p>

      {provider === "cloudflare" ? (
        <Field
          label="API token"
          htmlFor="issuer-cloudflare-token"
          hint={required ? t("common.required") : undefined}
        >
          <div className="field">
            <input
              id="issuer-cloudflare-token"
              type="password"
              autoComplete="new-password"
              value={value.apiToken}
              onChange={(event) => patch({ apiToken: event.target.value })}
            />
          </div>
        </Field>
      ) : (
        <>
          <Field
            label="AccessKey ID"
            htmlFor="issuer-aliyun-id"
            hint={required ? t("common.required") : undefined}
          >
            <div className="field">
              <input
                id="issuer-aliyun-id"
                value={value.accessKeyId}
                autoComplete="off"
                onChange={(event) => patch({ accessKeyId: event.target.value })}
              />
            </div>
          </Field>

          <Field
            label="AccessKey Secret"
            htmlFor="issuer-aliyun-secret"
            hint={required ? t("common.required") : undefined}
          >
            <div className="field">
              <input
                id="issuer-aliyun-secret"
                type="password"
                autoComplete="new-password"
                value={value.accessKeySecret}
                onChange={(event) => patch({ accessKeySecret: event.target.value })}
              />
            </div>
          </Field>
        </>
      )}

      <Field
        className="span-2"
        label={t("settings.certificateIssuers.endpoint")}
        htmlFor="issuer-endpoint"
        hint={t("settings.certificateIssuers.endpointHint")}
      >
        <div className="field">
          <input
            id="issuer-endpoint"
            value={value.endpoint}
            placeholder={
              provider === "cloudflare"
                ? "https://api.cloudflare.com/client/v4"
                : "https://alidns.aliyuncs.com"
            }
            onChange={(event) => patch({ endpoint: event.target.value })}
          />
        </div>
      </Field>
    </>
  );
}

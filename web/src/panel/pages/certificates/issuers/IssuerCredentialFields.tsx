import { useQuery } from "@tanstack/react-query";
import { listAllDeployments } from "@/panel/api";
import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import {
  buildProviderCredentials,
  credentialsInvalid,
  emptyIssuerCredentials,
  type IssuerCredentialState,
} from "./issuerCredentialModel";

export {
  buildProviderCredentials,
  credentialsInvalid,
  emptyIssuerCredentials,
  type IssuerCredentialState,
};

function endpointPlaceholder(provider: string): string {
  switch (provider) {
    case "cloudflare":
      return "https://api.cloudflare.com/client/v4";
    case "aliyun":
      return "https://alidns.aliyuncs.com";
    case "dnspod":
      return "dnspod.tencentcloudapi.com";
    case "route53":
      return "https://route53.amazonaws.com";
    case "webhook":
      return "https://dns.example.com/acme-hook";
    default:
      return "";
  }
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
  const deployments = useQuery({
    queryKey: ["gateway-deployments-all"],
    queryFn: listAllDeployments,
    enabled: provider === "http01",
  });

  if (provider === "http01") {
    return (
      <>
        <h3 className="f-permission-title f-span-2">{t("settings.certificateIssuers.http01Section")}</h3>
        <p className="f-field__hint f-span-2">{t("settings.certificateIssuers.http01Hint")}</p>
        <FormField
          id="issuer-http01-deployment"
          label={t("settings.certificateIssuers.http01Deployment")}
          hint={existing ? t("settings.certificateIssuers.http01KeepHint") : undefined}
          className="f-span-2"
        >
          <Select
            value={value.deploymentId}
            onChange={(event) => patch({ deploymentId: event.target.value, deploymentTouched: true })}
          >
            <option value="">{t("settings.certificateIssuers.http01AllGateways")}</option>
            {(deployments.data ?? []).map((item) => (
              <option key={item.id} value={item.id}>{item.name}</option>
            ))}
          </Select>
        </FormField>
      </>
    );
  }

  return (
    <>
      <h3 className="f-permission-title f-span-2">{t("settings.certificateIssuers.credentials")}</h3>
      <p className="f-field__hint f-span-2">
        {existing
          ? t("settings.certificateIssuers.credentialsKeepHint")
          : t("settings.certificateIssuers.credentialsNewHint")}
      </p>

      {provider === "cloudflare" ? (
        <FormField id="issuer-cloudflare-token" label={t("settings.certificateIssuers.cred.apiToken")} hint={required ? t("common.required") : undefined}>
          <Input
            type="password"
            autoComplete="new-password"
            value={value.apiToken}
            onChange={(event) => patch({ apiToken: event.target.value })}
          />
        </FormField>
      ) : null}

      {provider === "aliyun" || provider === "route53" ? (
        <>
          <FormField id="issuer-key-id" label={t("settings.certificateIssuers.cred.accessKeyId")} hint={required ? t("common.required") : undefined}>
            <Input
              value={value.accessKeyId}
              autoComplete="off"
              onChange={(event) => patch({ accessKeyId: event.target.value })}
            />
          </FormField>
          <FormField
            id="issuer-key-secret"
            label={provider === "route53"
              ? t("settings.certificateIssuers.cred.secretAccessKey")
              : t("settings.certificateIssuers.cred.accessKeySecret")}
            hint={required ? t("common.required") : undefined}
          >
            <Input
              type="password"
              autoComplete="new-password"
              value={value.accessKeySecret}
              onChange={(event) => patch({ accessKeySecret: event.target.value })}
            />
          </FormField>
        </>
      ) : null}

      {provider === "route53" ? (
        <FormField id="issuer-route53-region" label={t("settings.certificateIssuers.cred.region")} hint="us-east-1">
          <Input
            value={value.region}
            placeholder="us-east-1"
            onChange={(event) => patch({ region: event.target.value })}
          />
        </FormField>
      ) : null}

      {provider === "dnspod" ? (
        <>
          <FormField id="issuer-dnspod-id" label={t("settings.certificateIssuers.cred.secretId")} hint={required ? t("common.required") : undefined}>
            <Input
              value={value.secretId}
              autoComplete="off"
              onChange={(event) => patch({ secretId: event.target.value })}
            />
          </FormField>
          <FormField id="issuer-dnspod-key" label={t("settings.certificateIssuers.cred.secretKey")} hint={required ? t("common.required") : undefined}>
            <Input
              type="password"
              autoComplete="new-password"
              value={value.secretKey}
              onChange={(event) => patch({ secretKey: event.target.value })}
            />
          </FormField>
        </>
      ) : null}

      {provider === "webhook" ? (
        <FormField id="issuer-webhook-token" label={t("settings.certificateIssuers.cred.bearerToken")}>
          <Input
            type="password"
            autoComplete="new-password"
            value={value.token}
            onChange={(event) => patch({ token: event.target.value })}
          />
        </FormField>
      ) : null}

      <FormField
        id="issuer-endpoint"
        label={provider === "webhook"
          ? t("settings.certificateIssuers.cred.webhookUrl")
          : t("settings.certificateIssuers.endpoint")}
        hint={provider === "webhook"
          ? (required ? t("common.required") : undefined)
          : t("settings.certificateIssuers.endpointHint")}
        className="f-span-2"
      >
        <Input
          value={value.endpoint}
          placeholder={endpointPlaceholder(provider)}
          onChange={(event) => patch({ endpoint: event.target.value })}
        />
      </FormField>
    </>
  );
}

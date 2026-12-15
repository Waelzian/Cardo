import { FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

export type AuthMode = "public" | "login" | "role" | "api_key";

export function ExposeAuthFields({
  authMode,
  onAuthMode,
  resourceIdentifier,
  onResourceIdentifier,
  roleScopes,
  onRoleScopes,
  consumerGroupId,
  onConsumerGroupId,
  resources,
  groups,
}: {
  authMode: AuthMode;
  onAuthMode: (value: AuthMode) => void;
  resourceIdentifier: string;
  onResourceIdentifier: (value: string) => void;
  roleScopes: string;
  onRoleScopes: (value: string) => void;
  consumerGroupId: string;
  onConsumerGroupId: (value: string) => void;
  resources: readonly { identifier: string; displayName: string; enabled: boolean }[];
  groups: readonly { id: string; name: string; enabled: boolean }[];
}) {
  const { t } = useI18n();

  return (
    <>
      <FormField id="expose-auth" label={t("expose.auth")}>
        <Select value={authMode} onChange={(event) => onAuthMode(event.target.value as AuthMode)}>
          <option value="public">{t("expose.auth.public")}</option>
          <option value="login">{t("expose.auth.login")}</option>
          <option value="role">{t("expose.auth.role")}</option>
          <option value="api_key">{t("expose.auth.apiKey")}</option>
        </Select>
      </FormField>

      {authMode === "login" || authMode === "role" ? (
        <FormField id="expose-resource" label={t("expose.resource")} required
          hint={resources.length === 0 ? t("expose.noResources") : undefined}>
          <Select value={resourceIdentifier} onChange={(event) => onResourceIdentifier(event.target.value)}>
            <option value="">{t("common.select")}</option>
            {resources.filter((item) => item.enabled).map((item) => (
              <option key={item.identifier} value={item.identifier}>{item.displayName}</option>
            ))}
          </Select>
        </FormField>
      ) : null}

      {authMode === "role" ? (
        <FormField id="expose-scopes" label={t("expose.scopes")} hint={t("expose.scopesHint")}>
          <Input value={roleScopes} placeholder="orders:read, orders:write"
            onChange={(event) => onRoleScopes(event.target.value)} />
        </FormField>
      ) : null}

      {authMode === "api_key" ? (
        <FormField id="expose-group" label={t("expose.consumerGroup")} required>
          <Select value={consumerGroupId} onChange={(event) => onConsumerGroupId(event.target.value)}>
            <option value="">{t("common.select")}</option>
            {groups.filter((item) => item.enabled).map((item) => (
              <option key={item.id} value={item.id}>{item.name}</option>
            ))}
          </Select>
        </FormField>
      ) : null}
    </>
  );
}

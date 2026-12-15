import { errorMessage, fieldError } from "@/panel/api";
import type { ClientDetail, OidcClientType, ResourceSummary, ScopeInfo } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, FormField, Input, Select, Textarea } from "@/shared/components/ui/FormControls";
import { Modal } from "@/shared/components/ui/Modal";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { ClientLifetimeFields, ClientScopePicker } from "./ClientFormParts";
import { useClientForm } from "./useClientForm";

type Props = {
  client: ClientDetail | null;
  resources: ResourceSummary[];
  scopes: ScopeInfo[];
  onClose: () => void;
  onSaved: (client: ClientDetail, secret: string | null) => void;
};

const TYPES: OidcClientType[] = ["web", "spa", "native", "device", "service"];

const TYPE_LABELS: Record<OidcClientType, MessageKey> = {
  web: "clients.typeWeb",
  spa: "clients.typeSpa",
  native: "clients.typeNative",
  device: "clients.typeDevice",
  service: "clients.typeService",
};

export function ClientFormDialog({ client, resources, scopes, onClose, onSaved }: Props) {
  const { t } = useI18n();
  const form = useClientForm({ client, onSaved });
  const fieldErrorFor = (key: string) => fieldError(form.error, key);

  return (
    <Modal
      title={client ? t("clients.editTitle") : t("clients.createTitle")}
      onClose={onClose}
      wide
      footer={
        <>
          <Button variant="quiet" onClick={onClose}>{t("common.cancel")}</Button>
          <Button variant="primary" onClick={form.submit} busy={form.pending} disabled={!form.canSave}>
            {form.pending ? t("common.saving") : t("common.save")}
          </Button>
        </>
      }
    >
      <div className="f-form-grid">
        <FormField
          id="client-id"
          label={t("clients.clientId")}
          required={!client}
          error={fieldErrorFor("clientId")}
          hint={client ? t("clients.readOnlyId") : undefined}
        >
          <Input
            value={form.clientId}
            onChange={(event) => form.setClientId(event.target.value)}
            disabled={Boolean(client)}
            autoComplete="off"
            autoFocus={!client}
          />
        </FormField>

        <FormField id="client-type" label={t("clients.type")}>
          <Select
            value={form.type}
            onChange={(event) => form.setType(event.target.value as OidcClientType)}
            disabled={Boolean(client)}
          >
            {TYPES.map((value) => <option key={value} value={value}>{t(TYPE_LABELS[value])}</option>)}
          </Select>
        </FormField>

        <FormField id="client-name" label={t("common.displayName")} required error={fieldErrorFor("displayName")}>
          <Input value={form.displayName} onChange={(event) => form.setDisplayName(event.target.value)} />
        </FormField>

        <FormField id="client-consent" label={t("clients.consentMode")}>
          <Select
            value={form.consentMode}
            onChange={(event) => form.setConsentMode(event.target.value as "user" | "preauthorized")}
          >
            <option value="user">{t("clients.consentUser")}</option>
            <option value="preauthorized">{t("clients.consentPreauthorized")}</option>
          </Select>
        </FormField>

        <FormField id="client-enabled" label={t("common.enabled")}>
          <Checkbox checked={form.enabled} onChange={(event) => form.setEnabled(event.target.checked)} />
        </FormField>

        <FormField id="client-offline" label={t("clients.allowOfflineAccess")}>
          <Checkbox
            checked={form.allowOfflineAccess}
            onChange={(event) => form.setAllowOfflineAccess(event.target.checked)}
          />
        </FormField>

        <FormField id="client-redirects" label={t("clients.redirectUris")} hint={t("clients.onePerLine")}>
          <Textarea value={form.redirects} onChange={(event) => form.setRedirects(event.target.value)} />
        </FormField>

        <FormField id="client-post-logout" label={t("clients.postLogoutRedirectUris")} hint={t("clients.onePerLine")}>
          <Textarea value={form.postLogout} onChange={(event) => form.setPostLogout(event.target.value)} />
        </FormField>

        <FormField id="client-description" label={t("common.description")} className="f-span-2">
          <Textarea value={form.description} onChange={(event) => form.setDescription(event.target.value)} />
        </FormField>

        <ClientScopePicker
          resources={resources}
          scopes={scopes}
          resourceIds={form.resourceIds}
          scopeIds={form.scopeIds}
          onResources={form.setResourceIds}
          onScopes={form.setScopeIds}
        />

        <ClientLifetimeFields
          accessToken={form.accessLifetime}
          idToken={form.idLifetime}
          refreshToken={form.refreshLifetime}
          onAccessToken={form.setAccessLifetime}
          onIdToken={form.setIdLifetime}
          onRefreshToken={form.setRefreshLifetime}
        />
      </div>

      {form.error && !fieldErrorFor("clientId") && !fieldErrorFor("displayName") ? (
        <p className="f-form-error" role="alert">{errorMessage(form.error)}</p>
      ) : null}
    </Modal>
  );
}

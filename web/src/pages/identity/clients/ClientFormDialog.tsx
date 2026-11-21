import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { clientsApi, errorMessage, fieldError } from "@/api";
import type {
  ClientDetail,
  ClientWritePayload,
  CreateClientPayload,
  OidcClientType,
  ResourceSummary,
  ScopeInfo,
} from "@/api/types";
import { Field } from "@/components/layout/Field";
import { Modal } from "@/components/ui/Modal";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";
import type { MessageKey } from "@/i18n/messages";
import { ClientLifetimeFields, ClientScopePicker } from "./ClientFormParts";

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
  const { notify } = useToast();
  const summary = client?.summary;

  const [clientId, setClientId] = useState(summary?.clientId ?? "");
  const [type, setType] = useState<OidcClientType>(summary?.type ?? "web");
  const [displayName, setDisplayName] = useState(summary?.displayName ?? "");
  const [description, setDescription] = useState(client?.description ?? "");
  const [enabled, setEnabled] = useState(summary?.enabled ?? true);
  const [consentMode, setConsentMode] = useState(summary?.consentMode ?? "user");
  const [allowOfflineAccess, setAllowOfflineAccess] = useState(summary?.allowOfflineAccess ?? false);
  const [redirects, setRedirects] = useState((client?.redirectUris ?? []).join("\n"));
  const [postLogout, setPostLogout] = useState((client?.postLogoutRedirectUris ?? []).join("\n"));
  const [resourceIds, setResourceIds] = useState<string[]>(
    client?.allowedResources.map((resource) => resource.id) ?? [],
  );
  const [scopeIds, setScopeIds] = useState<string[]>(
    client?.allowedScopes.map((scope) => scope.id) ?? [],
  );
  const [accessLifetime, setAccessLifetime] = useState(
    client?.accessTokenLifetimeSeconds?.toString() ?? "",
  );
  const [idLifetime, setIdLifetime] = useState(
    client?.idTokenLifetimeSeconds?.toString() ?? "",
  );
  const [refreshLifetime, setRefreshLifetime] = useState(
    client?.refreshTokenLifetimeDays?.toString() ?? "",
  );
  const [error, setError] = useState<unknown>(null);

  const mutation = useMutation({
    mutationFn: async () => {
      const payload: ClientWritePayload = {
        displayName: displayName.trim(),
        description: description.trim() || null,
        enabled,
        consentMode: consentMode as ClientWritePayload["consentMode"],
        allowOfflineAccess,
        redirectUris: splitLines(redirects),
        postLogoutRedirectUris: splitLines(postLogout),
        allowedResourceIds: resourceIds,
        allowedScopeIds: scopeIds,
        accessTokenLifetimeSeconds: toNumber(accessLifetime),
        idTokenLifetimeSeconds: toNumber(idLifetime),
        refreshTokenLifetimeDays: toNumber(refreshLifetime),
      };

      if (client) {
        return { client: await clientsApi.update(client.summary.id, payload), secret: null };
      }

      const createPayload: CreateClientPayload = {
        ...payload,
        clientId: clientId.trim(),
        type,
      };
      const created = await clientsApi.create(createPayload);
      return { client: created.client, secret: created.clientSecret };
    },
    onSuccess: ({ client: saved, secret }) => {
      notify("success", client ? t("clients.updated") : t("clients.created"));
      onSaved(saved, secret);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  return (
    <Modal
      title={client ? t("clients.editTitle") : t("clients.createTitle")}
      onClose={onClose}
      wide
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
              || !displayName.trim()
              || (!client && !clientId.trim())
            }
          >
            {mutation.isPending ? t("common.saving") : t("common.save")}
          </button>
        </>
      }
    >
      <div className="form-grid">
        <Field
          label={t("clients.clientId")}
          htmlFor="client-id"
          error={fieldError(error, "clientId")}
          hint={client ? t("clients.readOnlyId") : undefined}
        >
          <div className="field">
            <input
              id="client-id"
              value={clientId}
              onChange={(event) => setClientId(event.target.value)}
              disabled={Boolean(client)}
              autoComplete="off"
            />
          </div>
        </Field>

        <Field label={t("clients.type")} htmlFor="client-type">
          <div className="field">
            <select
              id="client-type"
              value={type}
              onChange={(event) => setType(event.target.value as OidcClientType)}
              disabled={Boolean(client)}
            >
              {TYPES.map((value) => (
                <option key={value} value={value}>
                  {t(TYPE_LABELS[value])}
                </option>
              ))}
            </select>
          </div>
        </Field>

        <Field
          label={t("common.displayName")}
          htmlFor="client-name"
          error={fieldError(error, "displayName")}
        >
          <div className="field">
            <input
              id="client-name"
              value={displayName}
              onChange={(event) => setDisplayName(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("clients.consentMode")} htmlFor="client-consent">
          <div className="field">
            <select
              id="client-consent"
              value={consentMode}
              onChange={(event) => setConsentMode(event.target.value as "user" | "preauthorized")}
            >
              <option value="user">{t("clients.consentUser")}</option>
              <option value="preauthorized">{t("clients.consentPreauthorized")}</option>
            </select>
          </div>
        </Field>

        <div className="field-group span-2">
          <label className="check">
            <input
              type="checkbox"
              checked={enabled}
              onChange={(event) => setEnabled(event.target.checked)}
            />
            <span>{t("common.enabled")}</span>
          </label>
          <label className="check">
            <input
              type="checkbox"
              checked={allowOfflineAccess}
              onChange={(event) => setAllowOfflineAccess(event.target.checked)}
            />
            <span>{t("clients.allowOfflineAccess")}</span>
          </label>
        </div>

        <Field label={t("clients.redirectUris")} htmlFor="client-redirects" hint={t("clients.onePerLine")}>
          <div className="field field-area">
            <textarea
              id="client-redirects"
              value={redirects}
              onChange={(event) => setRedirects(event.target.value)}
            />
          </div>
        </Field>

        <Field
          label={t("clients.postLogoutRedirectUris")}
          htmlFor="client-post-logout"
          hint={t("clients.onePerLine")}
        >
          <div className="field field-area">
            <textarea
              id="client-post-logout"
              value={postLogout}
              onChange={(event) => setPostLogout(event.target.value)}
            />
          </div>
        </Field>

        <Field label={t("common.description")} htmlFor="client-description" className="span-2">
          <div className="field field-area">
            <textarea
              id="client-description"
              value={description}
              onChange={(event) => setDescription(event.target.value)}
            />
          </div>
        </Field>

        <ClientScopePicker
          resources={resources}
          scopes={scopes}
          resourceIds={resourceIds}
          scopeIds={scopeIds}
          onResources={setResourceIds}
          onScopes={setScopeIds}
        />

        <ClientLifetimeFields
          accessToken={accessLifetime}
          idToken={idLifetime}
          refreshToken={refreshLifetime}
          onAccessToken={setAccessLifetime}
          onIdToken={setIdLifetime}
          onRefreshToken={setRefreshLifetime}
        />
      </div>

      {error && !fieldError(error, "clientId") && !fieldError(error, "displayName") ? (
        <div className="notice notice--error" role="alert" style={{ marginTop: 14 }}>
          {errorMessage(error)}
        </div>
      ) : null}
    </Modal>
  );
}

function splitLines(value: string): string[] {
  return value
    .split("\n")
    .map((line) => line.trim())
    .filter(Boolean);
}

function toNumber(value: string): number | null {
  if (!value.trim()) {
    return null;
  }

  const parsed = Number(value);
  return Number.isFinite(parsed) && parsed > 0 ? Math.trunc(parsed) : null;
}

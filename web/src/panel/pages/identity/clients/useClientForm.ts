import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { clientsApi, errorMessage } from "@/panel/api";
import type {
  ClientDetail,
  ClientWritePayload,
  CreateClientPayload,
  OidcClientType,
} from "@/shared/api/types";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function useClientForm({ client, onSaved }: {
  client: ClientDetail | null;
  onSaved: (client: ClientDetail, secret: string | null) => void;
}) {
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

  return {
    clientId, setClientId,
    type, setType,
    displayName, setDisplayName,
    description, setDescription,
    enabled, setEnabled,
    consentMode, setConsentMode,
    allowOfflineAccess, setAllowOfflineAccess,
    redirects, setRedirects,
    postLogout, setPostLogout,
    resourceIds, setResourceIds,
    scopeIds, setScopeIds,
    accessLifetime, setAccessLifetime,
    idLifetime, setIdLifetime,
    refreshLifetime, setRefreshLifetime,
    error,
    pending: mutation.isPending,
    submit: () => mutation.mutate(),
    canSave: Boolean(displayName.trim()) && Boolean(client || clientId.trim()),
  };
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

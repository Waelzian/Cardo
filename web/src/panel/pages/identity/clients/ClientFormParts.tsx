import type { ResourceSummary, ScopeInfo } from "@/shared/api/types";
import { Checkbox, CheckboxGroup, FormField, Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ClientScopePicker({
  resources,
  scopes,
  resourceIds,
  scopeIds,
  onResources,
  onScopes,
}: {
  resources: ResourceSummary[];
  scopes: ScopeInfo[];
  resourceIds: string[];
  scopeIds: string[];
  onResources: (ids: string[]) => void;
  onScopes: (ids: string[]) => void;
}) {
  const { t } = useI18n();

  function toggle(list: string[], id: string): string[] {
    return list.includes(id) ? list.filter((item) => item !== id) : [...list, id];
  }

  return (
    <div className="f-span-2 f-form-grid">
      <CheckboxGroup legend={t("clients.allowedResources")}>
        {resources.map((resource) => (
          <label className="f-check-option" key={resource.id}>
            <Checkbox
              checked={resourceIds.includes(resource.id)}
              onChange={() => onResources(toggle(resourceIds, resource.id))}
            />
            <span>{resource.displayName} <span className="f-muted">{resource.identifier}</span></span>
          </label>
        ))}
      </CheckboxGroup>

      <CheckboxGroup legend={t("clients.allowedScopes")}>
        {scopes.filter((scope) => scope.name !== "cardo.panel").map((scope) => (
          <label className="f-check-option" key={scope.id}>
            <Checkbox
              checked={scopeIds.includes(scope.id)}
              onChange={() => onScopes(toggle(scopeIds, scope.id))}
            />
            <span>
              {scope.name}
              <span className="f-muted"> · {scope.resourceId ? scope.displayName : t("scopes.platform")}</span>
            </span>
          </label>
        ))}
      </CheckboxGroup>
    </div>
  );
}

export function ClientLifetimeFields({
  accessToken,
  idToken,
  refreshToken,
  onAccessToken,
  onIdToken,
  onRefreshToken,
}: {
  accessToken: string;
  idToken: string;
  refreshToken: string;
  onAccessToken: (value: string) => void;
  onIdToken: (value: string) => void;
  onRefreshToken: (value: string) => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <FormField id="client-access-lifetime" label={t("clients.accessTokenLifetime")}>
        <Input type="number" min={1} value={accessToken} onChange={(event) => onAccessToken(event.target.value)} />
      </FormField>
      <FormField id="client-id-lifetime" label={t("clients.idTokenLifetime")}>
        <Input type="number" min={1} value={idToken} onChange={(event) => onIdToken(event.target.value)} />
      </FormField>
      <FormField id="client-refresh-lifetime" label={t("clients.refreshTokenLifetime")}>
        <Input type="number" min={1} value={refreshToken} onChange={(event) => onRefreshToken(event.target.value)} />
      </FormField>
    </>
  );
}

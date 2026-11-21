import type { ResourceSummary, ScopeInfo } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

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
    <>
      <div className="field-group">
        <span className="field-label">{t("clients.allowedResources")}</span>
        <div className="check-group check-group--single scroll-check">
          {resources.map((resource) => (
            <label className="check" key={resource.id}>
              <input
                type="checkbox"
                checked={resourceIds.includes(resource.id)}
                onChange={() => onResources(toggle(resourceIds, resource.id))}
              />
              <span>
                {resource.displayName} <span className="muted">{resource.identifier}</span>
              </span>
            </label>
          ))}
        </div>
      </div>

      <div className="field-group">
        <span className="field-label">{t("clients.allowedScopes")}</span>
        <div className="check-group check-group--single scroll-check">
          {scopes.map((scope) => (
            <label className="check" key={scope.id}>
              <input
                type="checkbox"
                checked={scopeIds.includes(scope.id)}
                onChange={() => onScopes(toggle(scopeIds, scope.id))}
              />
              <span>
                {scope.name}
                <span className="muted">
                  {" "}
                  · {scope.resourceId ? scope.displayName : t("scopes.platform")}
                </span>
              </span>
            </label>
          ))}
        </div>
      </div>
    </>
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
      <Field label={t("clients.accessTokenLifetime")} htmlFor="client-access-lifetime">
        <div className="field">
          <input
            id="client-access-lifetime"
            type="number"
            min={1}
            value={accessToken}
            onChange={(event) => onAccessToken(event.target.value)}
          />
        </div>
      </Field>

      <Field label={t("clients.idTokenLifetime")} htmlFor="client-id-lifetime">
        <div className="field">
          <input
            id="client-id-lifetime"
            type="number"
            min={1}
            value={idToken}
            onChange={(event) => onIdToken(event.target.value)}
          />
        </div>
      </Field>

      <Field label={t("clients.refreshTokenLifetime")} htmlFor="client-refresh-lifetime">
        <div className="field">
          <input
            id="client-refresh-lifetime"
            type="number"
            min={1}
            value={refreshToken}
            onChange={(event) => onRefreshToken(event.target.value)}
          />
        </div>
      </Field>
    </>
  );
}

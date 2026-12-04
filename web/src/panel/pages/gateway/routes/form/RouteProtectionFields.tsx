import type { GatewayConsumer, GatewayConsumerGroup } from "@/shared/api/types";
import { Checkbox, FieldFrame, FormField, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { unmappedScopeMethods, type RouteFormState } from "./routeFormModel";
import "../RoutesWorkspace.css";

export function RouteProtectionFields({
  state,
  patch,
  identityMode,
  scopeOptions,
  hasResource,
  consumers,
  groups,
}: {
  state: RouteFormState;
  patch: (value: Partial<RouteFormState>) => void;
  identityMode: "cardo" | "native" | "hybrid";
  scopeOptions: string[];
  hasResource: boolean;
  consumers: GatewayConsumer[];
  groups: GatewayConsumerGroup[];
}) {
  const { t } = useI18n();
  const unmapped = unmappedScopeMethods(state);
  const modeLabel = t(
    identityMode === "cardo"
      ? "gateway.security.modeCardo"
      : identityMode === "native"
        ? "gateway.security.modeNative"
        : "gateway.security.modeHybrid",
  );

  const setProtection = (protection: string) => {
    if (protection === "api_key") {
      patch({
        protection,
        methodScopes: {},
        bindingMode: state.bindingMode || "consumer",
      });
      return;
    }

    if (protection === "anonymous" || protection === "native") {
      patch({ protection, methodScopes: {}, bindingMode: "", consumerIds: [], consumerGroupId: "" });
      return;
    }

    patch({ protection, bindingMode: "", consumerIds: [], consumerGroupId: "" });
  };

  const toggleScope = (method: string, scope: string, checked: boolean) => {
    const current = state.methodScopes[method] ?? [];
    const next = checked
      ? [...new Set([...current, scope])]
      : current.filter((item) => item !== scope);

    patch({ methodScopes: { ...state.methodScopes, [method]: next } });
  };

  const toggleConsumer = (id: string, checked: boolean) => {
    patch({
      consumerIds: checked
        ? [...new Set([...state.consumerIds, id])]
        : state.consumerIds.filter((item) => item !== id),
    });
  };

  return (
    <>
      <h3 className="routes-form-section">{t("gateway.routes.form.protectionSection")}</h3>

      <div className="f-notice" role="note">
        <b>
          {t("gateway.routes.form.identityModeBanner", { mode: modeLabel })}
        </b>
        <p className="f-field__hint">{t("gateway.routes.form.identityModeBannerHint")}</p>
      </div>

      <div className="f-form-grid">
        <FormField
          id="gateway-route-protection"
          label={t("gateway.routes.form.protection")}
          hint={
            state.protection === "bearer"
              ? t("gateway.routes.form.bearerHint")
              : state.protection === "api_key"
                ? t("gateway.routes.form.apiKeyHint")
                : state.protection === "native"
                  ? t("gateway.routes.form.nativeHint")
                  : t("gateway.routes.form.anonymousHint")
          }
        >
          <Select
            value={state.protection}
            onChange={(event) => setProtection(event.target.value)}
          >
            {identityMode !== "native" ? (
              <optgroup label={t("gateway.routes.form.protectionGroupCardo")}>
                <option value="bearer">{t("gateway.routes.form.bearer")}</option>
                <option value="api_key">{t("gateway.routes.form.apiKey")}</option>
              </optgroup>
            ) : null}
            <optgroup label={t("gateway.routes.form.protectionGroupNone")}>
              <option value="anonymous">{t("gateway.routes.form.anonymous")}</option>
            </optgroup>
            {identityMode !== "cardo" ? (
              <optgroup label={t("gateway.routes.form.protectionGroupNative")}>
                <option value="native">{t("gateway.routes.form.native")}</option>
              </optgroup>
            ) : null}
          </Select>
        </FormField>

        {state.protection === "bearer" ? (
          <FieldFrame
            className="f-span-2"
            label={t("gateway.routes.form.methodScopes")}
            hint={t("gateway.routes.form.methodScopesHint")}
            error={
              !hasResource
                ? t("gateway.routes.form.resourceRequired")
                : unmapped.length > 0
                  ? t("gateway.routes.form.scopeGap", { methods: unmapped.join(", ") })
                  : null
            }
          >
            {state.methods.length === 0 ? (
              <p className="f-field__hint">{t("gateway.routes.form.methodsFirst")}</p>
            ) : (
              <div className="routes-scope-matrix">
                {state.methods.map((method) => (
                  <div className="routes-scope-row" key={method}>
                    <span className="routes-scope-method">{method}</span>
                    <div className="f-check-options">
                      {scopeOptions.length === 0 ? (
                        <span className="f-field__hint">{t("gateway.routes.form.scopesEmpty")}</span>
                      ) : (
                        scopeOptions.map((scope) => (
                          <label className="f-check-option" key={scope}>
                            <Checkbox
                              checked={(state.methodScopes[method] ?? []).includes(scope)}
                              onChange={(event) =>
                                toggleScope(method, scope, event.target.checked)
                              }
                            />
                            <span>{scope}</span>
                          </label>
                        ))
                      )}
                    </div>
                  </div>
                ))}
                {state.methods.includes("HEAD") && state.methods.includes("GET") ? (
                  <p className="f-field__hint">{t("gateway.routes.form.headFollowsGet")}</p>
                ) : null}
              </div>
            )}
          </FieldFrame>
        ) : null}

        {state.protection === "api_key" ? (
          <FieldFrame
            className="f-span-2"
            label={t("gateway.routes.form.consumerBinding")}
            hint={t("gateway.routes.form.consumerBindingHint")}
          >
            <div className="routes-binding">
              <Select
                aria-label={t("gateway.routes.form.bindingMode")}
                value={state.bindingMode}
                onChange={(event) =>
                  patch({
                    bindingMode: event.target.value as RouteFormState["bindingMode"],
                    consumerIds: [],
                    consumerGroupId: "",
                  })
                }
              >
                <option value="consumer">{t("gateway.consumers.title")}</option>
                <option value="group">{t("gateway.consumers.groups")}</option>
              </Select>

              {state.bindingMode === "group" ? (
                <Select
                  aria-label={t("gateway.consumers.groups")}
                  value={state.consumerGroupId}
                  onChange={(event) => patch({ consumerGroupId: event.target.value })}
                >
                  <option value="">{t("common.select")}</option>
                  {groups.map((group) => (
                    <option key={group.id} value={group.id}>
                      {group.name}
                    </option>
                  ))}
                </Select>
              ) : (
                <div className="f-check-options">
                  {consumers.length === 0 ? (
                    <span className="f-field__hint">{t("gateway.consumers.empty")}</span>
                  ) : (
                    consumers.map((consumer) => (
                      <label className="f-check-option" key={consumer.id}>
                        <Checkbox
                          checked={state.consumerIds.includes(consumer.id)}
                          onChange={(event) => toggleConsumer(consumer.id, event.target.checked)}
                        />
                        <span>{consumer.displayName}</span>
                      </label>
                    ))
                  )}
                </div>
              )}
            </div>
          </FieldFrame>
        ) : null}
      </div>
    </>
  );
}

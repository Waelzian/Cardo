import type { GatewayConsumer, GatewayConsumerGroup } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { unmappedScopeMethods, type RouteFormState } from "./routeFormModel";

export function RouteProtectionFields({
  state,
  patch,
  scopeOptions,
  hasResource,
  consumers,
  groups,
}: {
  state: RouteFormState;
  patch: (value: Partial<RouteFormState>) => void;
  scopeOptions: string[];
  hasResource: boolean;
  consumers: GatewayConsumer[];
  groups: GatewayConsumerGroup[];
}) {
  const { t } = useI18n();
  const unmapped = unmappedScopeMethods(state);

  const setProtection = (protection: string) => {
    if (protection === "api_key") {
      patch({
        protection,
        methodScopes: {},
        bindingMode: state.bindingMode || "consumer",
      });
      return;
    }

    if (protection === "public") {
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
      <h3 className="form-section">{t("gateway.routes.form.protectionSection")}</h3>

      <div className="form-grid">
        <Field
          label={t("gateway.routes.form.protection")}
          htmlFor="gateway-route-protection"
          hint={
            state.protection === "bearer"
              ? t("gateway.routes.form.bearerHint")
              : state.protection === "api_key"
                ? t("gateway.routes.form.apiKeyHint")
                : t("gateway.routes.form.publicHint")
          }
        >
          <div className="field">
            <select
              id="gateway-route-protection"
              value={state.protection}
              onChange={(event) => setProtection(event.target.value)}
            >
              <option value="bearer">{t("gateway.routes.form.bearer")}</option>
              <option value="public">{t("gateway.routes.form.public")}</option>
              <option value="api_key">{t("gateway.routes.form.apiKey")}</option>
            </select>
          </div>
        </Field>

        {state.protection === "bearer" ? (
          <Field
            className="span-2"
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
              <p className="hint">{t("gateway.routes.form.methodsFirst")}</p>
            ) : (
              <div className="scope-matrix">
                {state.methods.map((method) => (
                  <div className="scope-row" key={method}>
                    <span className="scope-method">{method}</span>
                    <div className="check-group">
                      {scopeOptions.length === 0 ? (
                        <span className="hint">{t("gateway.routes.form.scopesEmpty")}</span>
                      ) : (
                        scopeOptions.map((scope) => (
                          <label className="check" key={scope}>
                            <input
                              type="checkbox"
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
                  <p className="hint">{t("gateway.routes.form.headFollowsGet")}</p>
                ) : null}
              </div>
            )}
          </Field>
        ) : null}

        {state.protection === "api_key" ? (
          <Field
            className="span-2"
            label={t("gateway.routes.form.consumerBinding")}
            hint={t("gateway.routes.form.consumerBindingHint")}
          >
            <div className="binding-editor">
              <div className="field field-kind">
                <select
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
                </select>
              </div>

              {state.bindingMode === "group" ? (
                <div className="field field-grow">
                  <select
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
                  </select>
                </div>
              ) : (
                <div className="check-group binding-consumers">
                  {consumers.length === 0 ? (
                    <span className="hint">{t("gateway.consumers.empty")}</span>
                  ) : (
                    consumers.map((consumer) => (
                      <label className="check" key={consumer.id}>
                        <input
                          type="checkbox"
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
          </Field>
        ) : null}
      </div>
    </>
  );
}

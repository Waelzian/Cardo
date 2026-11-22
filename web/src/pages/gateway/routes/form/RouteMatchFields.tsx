import { Plus } from "lucide-react";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { ConditionRows } from "./ConditionRows";
import {
  HTTP_METHODS,
  PATH_TYPES,
  type PathRow,
  type RouteFormState,
} from "./routeFormModel";

export function RouteMatchFields({
  state,
  patch,
  varsInvalid,
}: {
  state: RouteFormState;
  patch: (value: Partial<RouteFormState>) => void;
  varsInvalid: boolean;
}) {
  const { t } = useI18n();
  const regexLike = state.paths.some((path) => path.type === "regex" || path.type === "parameterized");

  const updatePath = (index: number, next: Partial<PathRow>) =>
    patch({
      paths: state.paths.map((path, position) =>
        position === index ? { ...path, ...next } : path,
      ),
    });

  const toggleMethod = (method: string, checked: boolean) =>
    patch({
      methods: checked
        ? [...new Set([...state.methods, method])]
        : state.methods.filter((item) => item !== method),
    });

  return (
    <>
      <h3 className="form-section">{t("gateway.routes.form.matching")}</h3>

      <div className="form-grid">
        <Field
          className="span-2"
          label={t("gateway.routes.form.paths")}
          hint={
            regexLike
              ? t("gateway.routes.form.regexPriorityHint")
              : t("gateway.routes.form.pathsHint")
          }
        >
          <div className="line-editor">
            {state.paths.map((path, index) => (
              <div className="path-line" key={index}>
                <div className="field">
                  <input
                    aria-label={t("gateway.routes.form.paths")}
                    value={path.value}
                    placeholder="/api/orders/:id"
                    onChange={(event) => updatePath(index, { value: event.target.value })}
                  />
                </div>
                <div className="field field-kind">
                  <select
                    aria-label={t("gateway.routes.form.pathType")}
                    value={path.type}
                    onChange={(event) => updatePath(index, { type: event.target.value })}
                  >
                    {PATH_TYPES.map((type) => (
                      <option key={type} value={type}>
                        {t(`gateway.routes.form.pathType.${type}` as "gateway.routes.form.pathType.exact")}
                      </option>
                    ))}
                  </select>
                </div>
                <button
                  type="button"
                  className="btn btn-small btn-quiet"
                  aria-label={t("common.remove")}
                  disabled={state.paths.length === 1}
                  onClick={() =>
                    patch({ paths: state.paths.filter((_, position) => position !== index) })
                  }
                >
                  ×
                </button>
              </div>
            ))}

            <button
              type="button"
              className="btn btn-small"
              onClick={() => patch({ paths: [...state.paths, { value: "", type: "prefix" }] })}
            >
              <Plus size={12} strokeWidth={1.5} aria-hidden="true" />
              {t("gateway.routes.form.addPath")}
            </button>
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.hosts")}
          htmlFor="gateway-route-hosts"
          hint={t("gateway.routes.form.hostsHint")}
        >
          <div className="field">
            <input
              id="gateway-route-hosts"
              value={state.hosts}
              onChange={(event) => patch({ hosts: event.target.value })}
              placeholder="api.example.com, *.example.com"
            />
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.remoteAddrs")}
          htmlFor="gateway-route-remote-addrs"
          hint={t("gateway.routes.form.remoteAddrsHint")}
        >
          <div className="field">
            <input
              id="gateway-route-remote-addrs"
              value={state.remoteAddrs}
              onChange={(event) => patch({ remoteAddrs: event.target.value })}
              placeholder="10.0.0.0/8, 192.168.1.0/24"
            />
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.methods")}
          htmlFor="gateway-route-methods"
          hint={t("gateway.routes.form.methodsHint")}
        >
          <div className="check-group" id="gateway-route-methods">
            {HTTP_METHODS.map((method) => (
              <label className="check" key={method}>
                <input
                  type="checkbox"
                  checked={state.methods.includes(method)}
                  onChange={(event) => toggleMethod(method, event.target.checked)}
                />
                <span>{method}</span>
              </label>
            ))}
          </div>
        </Field>

        <div className="field-group">
          <label className="check">
            <input
              type="checkbox"
              checked={state.enableWebsocket}
              onChange={(event) => patch({ enableWebsocket: event.target.checked })}
            />
            <span>{t("gateway.routes.form.websocket")}</span>
          </label>
          <span className="hint">{t("gateway.routes.form.websocketHint")}</span>
        </div>

        <Field
          className="span-2"
          label={t("gateway.routes.form.vars")}
          hint={t("gateway.routes.form.varsHint")}
          error={varsInvalid ? t("gateway.routes.form.conditionIncomplete") : null}
        >
          <ConditionRows
            rows={state.vars}
            onChange={(rows) => patch({ vars: rows })}
            ariaLabel={t("gateway.routes.form.vars")}
            addLabel={t("gateway.routes.form.addCondition")}
          />
        </Field>
      </div>
    </>
  );
}

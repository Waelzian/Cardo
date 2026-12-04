import { Plus } from "lucide-react";
import { Button } from "@/shared/components/ui/Button";
import { Checkbox, CheckboxGroup, FieldFrame, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { ConditionRows } from "./ConditionRows";
import {
  HTTP_METHODS,
  PATH_TYPES,
  type PathRow,
  type RouteFormState,
} from "./routeFormModel";
import "../RoutesWorkspace.css";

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
      <h3 className="routes-form-section">{t("gateway.routes.form.matching")}</h3>

      <div className="f-form-grid">
        <FieldFrame
          className="f-span-2"
          label={t("gateway.routes.form.paths")}
          hint={
            regexLike
              ? t("gateway.routes.form.regexPriorityHint")
              : t("gateway.routes.form.pathsHint")
          }
        >
          <div className="routes-rows">
            {state.paths.map((path, index) => (
              <div className="routes-line" key={index}>
                <Input
                  aria-label={t("gateway.routes.form.paths")}
                  value={path.value}
                  placeholder="/api/orders/:id"
                  onChange={(event) => updatePath(index, { value: event.target.value })}
                />
                <Select
                  aria-label={t("gateway.routes.form.pathType")}
                  value={path.type}
                  onChange={(event) => updatePath(index, { type: event.target.value })}
                >
                  {PATH_TYPES.map((type) => (
                    <option key={type} value={type}>
                      {t(`gateway.routes.form.pathType.${type}` as "gateway.routes.form.pathType.exact")}
                    </option>
                  ))}
                </Select>
                <Button
                  size="small"
                  variant="quiet"
                  aria-label={t("common.remove")}
                  disabled={state.paths.length === 1}
                  onClick={() =>
                    patch({ paths: state.paths.filter((_, position) => position !== index) })
                  }
                >
                  ×
                </Button>
              </div>
            ))}

            <Button
              size="small"
              variant="secondary"
              className="routes-line-add"
              onClick={() => patch({ paths: [...state.paths, { value: "", type: "prefix" }] })}
            >
              <Plus size={12} strokeWidth={1.5} aria-hidden="true" />
              {t("gateway.routes.form.addPath")}
            </Button>
          </div>
        </FieldFrame>

        <FormField
          id="gateway-route-hosts"
          label={t("gateway.routes.form.hosts")}
          hint={t("gateway.routes.form.hostsHint")}
        >
          <Input
            value={state.hosts}
            onChange={(event) => patch({ hosts: event.target.value })}
            placeholder="api.example.com, *.example.com"
          />
        </FormField>

        <FormField
          id="gateway-route-remote-addrs"
          label={t("gateway.routes.form.remoteAddrs")}
          hint={t("gateway.routes.form.remoteAddrsHint")}
        >
          <Input
            value={state.remoteAddrs}
            onChange={(event) => patch({ remoteAddrs: event.target.value })}
            placeholder="10.0.0.0/8, 192.168.1.0/24"
          />
        </FormField>

        <CheckboxGroup
          legend={t("gateway.routes.form.methods")}
          hint={t("gateway.routes.form.methodsHint")}
        >
          {HTTP_METHODS.map((method) => (
            <label className="f-check-option" key={method}>
              <Checkbox
                checked={state.methods.includes(method)}
                onChange={(event) => toggleMethod(method, event.target.checked)}
              />
              <span>{method}</span>
            </label>
          ))}
        </CheckboxGroup>

        <FormField
          id="gateway-route-websocket"
          label={t("gateway.routes.form.websocket")}
          hint={t("gateway.routes.form.websocketHint")}
        >
          <Checkbox
            checked={state.enableWebsocket}
            onChange={(event) => patch({ enableWebsocket: event.target.checked })}
          />
        </FormField>

        <FieldFrame
          className="f-span-2"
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
        </FieldFrame>
      </div>
    </>
  );
}

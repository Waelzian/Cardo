import type { GatewayApplication } from "@/api/types";
import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import type { RouteFormState } from "./routeFormModel";

export function RouteBasicsFields({
  state,
  patch,
  applications,
  nameError,
}: {
  state: RouteFormState;
  patch: (value: Partial<RouteFormState>) => void;
  applications: GatewayApplication[];
  nameError: string | null;
}) {
  const { t } = useI18n();

  return (
    <>
      <h3 className="form-section">{t("gateway.routes.form.basics")}</h3>

      <div className="form-grid">
        <Field label={t("gateway.routes.form.kind")} htmlFor="gateway-route-kind" hint={t("gateway.routes.form.kindHint")}>
          <div className="field">
            <select
              id="gateway-route-kind"
              value={state.kind}
              onChange={(event) =>
                patch(
                  event.target.value === "stream"
                    ? { kind: "stream", protection: "public" }
                    : { kind: "http" },
                )
              }
            >
              <option value="http">{t("gateway.routes.kind.http")}</option>
              <option value="stream">{t("gateway.routes.kind.stream")}</option>
            </select>
          </div>
        </Field>

        <Field label={t("gateway.routes.form.application")} htmlFor="gateway-route-app">
          <div className="field">
            <select
              id="gateway-route-app"
              value={state.applicationId}
              onChange={(event) => patch({ applicationId: event.target.value })}
            >
              {applications.map((application) => (
                <option key={application.id} value={application.id}>
                  {application.name}
                </option>
              ))}
            </select>
          </div>
        </Field>

        <Field label={t("common.name")} htmlFor="gateway-route-name" error={nameError}>
          <div className="field">
            <input
              id="gateway-route-name"
              value={state.name}
              onChange={(event) => patch({ name: event.target.value })}
              autoFocus
            />
          </div>
        </Field>

        <Field label={t("common.description")} htmlFor="gateway-route-description">
          <div className="field">
            <input
              id="gateway-route-description"
              value={state.description}
              onChange={(event) => patch({ description: event.target.value })}
            />
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.priority")}
          htmlFor="gateway-route-priority"
          hint={t("gateway.routes.form.priorityHint")}
        >
          <div className="field">
            <input
              id="gateway-route-priority"
              type="number"
              value={state.priority}
              onChange={(event) => patch({ priority: Number(event.target.value) || 0 })}
            />
          </div>
        </Field>

        <div className="field-group">
          <label className="check">
            <input
              type="checkbox"
              checked={state.enabled}
              onChange={(event) => patch({ enabled: event.target.checked })}
            />
            <span>{t("gateway.routes.form.enabled")}</span>
          </label>
        </div>
      </div>
    </>
  );
}

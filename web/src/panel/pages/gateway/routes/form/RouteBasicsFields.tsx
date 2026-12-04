import type { GatewayApplication } from "@/shared/api/types";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import type { RouteFormState } from "./routeFormModel";
import "../RoutesWorkspace.css";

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
      <h3 className="routes-form-section">{t("gateway.routes.form.basics")}</h3>

      <div className="f-form-grid">
        <FormField
          id="gateway-route-kind"
          label={t("gateway.routes.form.kind")}
          hint={t("gateway.routes.form.kindHint")}
        >
          <Select
            value={state.kind}
            onChange={(event) =>
              patch(
                event.target.value === "stream"
                  ? { kind: "stream", protection: "anonymous" }
                  : { kind: "http" },
              )
            }
          >
            <option value="http">{t("gateway.routes.kind.http")}</option>
            <option value="stream">{t("gateway.routes.kind.stream")}</option>
          </Select>
        </FormField>

        <FormField id="gateway-route-app" label={t("gateway.routes.form.application")}>
          <Select
            value={state.applicationId}
            onChange={(event) => patch({ applicationId: event.target.value })}
          >
            {applications.map((application) => (
              <option key={application.id} value={application.id}>
                {application.name}
              </option>
            ))}
          </Select>
        </FormField>

        <FormField id="gateway-route-name" label={t("common.name")} error={nameError}>
          <Input
            value={state.name}
            onChange={(event) => patch({ name: event.target.value })}
            autoFocus
            maxLength={128}
          />
        </FormField>

        <FormField id="gateway-route-description" label={t("common.description")}>
          <Input
            value={state.description}
            onChange={(event) => patch({ description: event.target.value })}
            maxLength={256}
          />
        </FormField>

        <FormField
          id="gateway-route-priority"
          label={t("gateway.routes.form.priority")}
          hint={t("gateway.routes.form.priorityHint")}
        >
          <Input
            type="number"
            value={state.priority}
            onChange={(event) => patch({ priority: Number(event.target.value) || 0 })}
          />
        </FormField>

        <FormField id="gateway-route-enabled" className="f-span-2" label={t("gateway.routes.form.enabled")}>
          <Checkbox
            checked={state.enabled}
            onChange={(event) => patch({ enabled: event.target.checked })}
          />
        </FormField>
      </div>
    </>
  );
}

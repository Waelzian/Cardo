import { Checkbox, FormField, Input, Select } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { RouteFormState } from "./routeFormModel";
import "../RoutesWorkspace.css";

export function RouteStreamFields({
  state,
  patch,
}: {
  state: RouteFormState;
  patch: (value: Partial<RouteFormState>) => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <h3 className="routes-form-section">{t("gateway.routes.form.streamSection")}</h3>

      <div className="f-form-grid">
        <FormField
          id="gateway-route-server-addr"
          label={t("gateway.routes.form.serverAddr")}
          hint={t("gateway.routes.form.serverAddrHint")}
        >
          <Input
            value={state.serverAddr}
            onChange={(event) => patch({ serverAddr: event.target.value })}
            placeholder="0.0.0.0"
          />
        </FormField>

        <FormField
          id="gateway-route-server-port"
          label={t("gateway.routes.form.serverPort")}
          hint={t("gateway.routes.form.serverPortHint")}
        >
          <Input
            type="number"
            min={1}
            max={65535}
            value={state.serverPort || ""}
            onChange={(event) => patch({ serverPort: Number(event.target.value) || 0 })}
          />
        </FormField>

        <FormField
          id="gateway-route-remote-addr"
          label={t("gateway.routes.form.remoteAddr")}
          hint={t("gateway.routes.form.remoteAddrHint")}
        >
          <Input
            value={state.remoteAddr}
            onChange={(event) => patch({ remoteAddr: event.target.value })}
            placeholder="10.0.0.0/8"
          />
        </FormField>

        <FormField id="gateway-route-sni-mode" label={t("gateway.routes.form.sniMode")}>
          <Select
            value={state.sniMode}
            onChange={(event) =>
              patch({ sniMode: event.target.value as RouteFormState["sniMode"] })
            }
          >
            <option value="none">{t("gateway.routes.form.sniNone")}</option>
            <option value="sni">{t("gateway.routes.form.sniSingle")}</option>
            <option value="snis">{t("gateway.routes.form.sniList")}</option>
          </Select>
        </FormField>

        {state.sniMode === "sni" ? (
          <FormField id="gateway-route-sni" label="SNI" hint={t("gateway.routes.form.sniHint")}>
            <Input
              value={state.sni}
              onChange={(event) => patch({ sni: event.target.value })}
              placeholder="tls.example.com"
            />
          </FormField>
        ) : null}

        {state.sniMode === "snis" ? (
          <FormField
            id="gateway-route-snis"
            label={t("gateway.routes.form.sniList")}
            hint={t("gateway.routes.form.snisHint")}
          >
            <Input
              value={state.snis}
              onChange={(event) => patch({ snis: event.target.value })}
              placeholder="api.example.com, *.example.com"
            />
          </FormField>
        ) : null}

        <FormField
          id="gateway-route-tls-passthrough"
          label="tls_passthrough"
          hint={t("gateway.routes.form.tlsPassthroughHint")}
        >
          <Checkbox
            checked={state.tlsPassthrough}
            onChange={(event) => patch({ tlsPassthrough: event.target.checked })}
          />
        </FormField>

        <p className="f-field__hint f-span-2">{t("gateway.routes.form.streamProtectionHint")}</p>
      </div>
    </>
  );
}

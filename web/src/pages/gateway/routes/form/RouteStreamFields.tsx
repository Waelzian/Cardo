import { Field } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import type { RouteFormState } from "./routeFormModel";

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
      <h3 className="form-section">{t("gateway.routes.form.streamSection")}</h3>

      <div className="form-grid">
        <Field
          label={t("gateway.routes.form.serverAddr")}
          htmlFor="gateway-route-server-addr"
          hint={t("gateway.routes.form.serverAddrHint")}
        >
          <div className="field">
            <input
              id="gateway-route-server-addr"
              value={state.serverAddr}
              onChange={(event) => patch({ serverAddr: event.target.value })}
              placeholder="0.0.0.0"
            />
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.serverPort")}
          htmlFor="gateway-route-server-port"
          hint={t("gateway.routes.form.serverPortHint")}
        >
          <div className="field">
            <input
              id="gateway-route-server-port"
              type="number"
              min={1}
              max={65535}
              value={state.serverPort || ""}
              onChange={(event) => patch({ serverPort: Number(event.target.value) || 0 })}
            />
          </div>
        </Field>

        <Field
          label={t("gateway.routes.form.remoteAddr")}
          htmlFor="gateway-route-remote-addr"
          hint={t("gateway.routes.form.remoteAddrHint")}
        >
          <div className="field">
            <input
              id="gateway-route-remote-addr"
              value={state.remoteAddr}
              onChange={(event) => patch({ remoteAddr: event.target.value })}
              placeholder="10.0.0.0/8"
            />
          </div>
        </Field>

        <Field label={t("gateway.routes.form.sniMode")} htmlFor="gateway-route-sni-mode">
          <div className="field">
            <select
              id="gateway-route-sni-mode"
              value={state.sniMode}
              onChange={(event) =>
                patch({ sniMode: event.target.value as RouteFormState["sniMode"] })
              }
            >
              <option value="none">{t("gateway.routes.form.sniNone")}</option>
              <option value="sni">{t("gateway.routes.form.sniSingle")}</option>
              <option value="snis">{t("gateway.routes.form.sniList")}</option>
            </select>
          </div>
        </Field>

        {state.sniMode === "sni" ? (
          <Field label="SNI" htmlFor="gateway-route-sni" hint={t("gateway.routes.form.sniHint")}>
            <div className="field">
              <input
                id="gateway-route-sni"
                value={state.sni}
                onChange={(event) => patch({ sni: event.target.value })}
                placeholder="tls.example.com"
              />
            </div>
          </Field>
        ) : null}

        {state.sniMode === "snis" ? (
          <Field label={t("gateway.routes.form.sniList")} htmlFor="gateway-route-snis" hint={t("gateway.routes.form.snisHint")}>
            <div className="field">
              <input
                id="gateway-route-snis"
                value={state.snis}
                onChange={(event) => patch({ snis: event.target.value })}
                placeholder="api.example.com, *.example.com"
              />
            </div>
          </Field>
        ) : null}

        <div className="field-group">
          <label className="check">
            <input
              type="checkbox"
              checked={state.tlsPassthrough}
              onChange={(event) => patch({ tlsPassthrough: event.target.checked })}
            />
            <span>tls_passthrough</span>
          </label>
          <span className="hint">{t("gateway.routes.form.tlsPassthroughHint")}</span>
        </div>

        <p className="hint span-2">{t("gateway.routes.form.streamProtectionHint")}</p>
      </div>
    </>
  );
}

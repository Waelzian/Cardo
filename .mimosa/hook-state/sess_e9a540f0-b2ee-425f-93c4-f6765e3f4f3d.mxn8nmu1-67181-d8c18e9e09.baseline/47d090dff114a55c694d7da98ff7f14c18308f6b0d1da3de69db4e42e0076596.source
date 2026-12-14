import type { Server } from "@/shared/api/types";
import { Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { EXPOSE_MODES, modeUnavailable, resolveExposeHost, type ExposeMode } from "./exposeModel";

/** 暴露路径选择：同机 / 内网 / 隧道 / 公网 / 自定义主机。 */
export function ExposeNetworkPicker({ server, mode, customHost, onMode, onCustomHost }: {
  server: Pick<Server, "privateIp" | "tunnelIp" | "publicIp"> | null;
  mode: ExposeMode;
  customHost: string;
  onMode: (mode: ExposeMode) => void;
  onCustomHost: (value: string) => void;
}) {
  const { t } = useI18n();

  return (
    <fieldset className="expose-modes">
      <legend>{t("expose.network")}</legend>
      {EXPOSE_MODES.map((item) => {
        const missing = modeUnavailable(item, server);
        return (
          <label key={item} className={`expose-mode${mode === item ? " expose-mode--active" : ""}`}>
            <input type="radio" name="expose-mode" value={item} checked={mode === item}
              disabled={missing} onChange={() => onMode(item)} />
            <span className="expose-mode__body">
              <b>{t(`expose.mode.${item}`)}</b>
              <code className="mono">{resolveExposeHost(item, server) ?? "—"}</code>
            </span>
          </label>
        );
      })}
      <label className={`expose-mode${mode === "custom" ? " expose-mode--active" : ""}`}>
        <input type="radio" name="expose-mode" value="custom" checked={mode === "custom"}
          onChange={() => onMode("custom")} />
        <span className="expose-mode__body">
          <b>{t("expose.mode.custom")}</b>
          <Input value={customHost} placeholder="10.0.0.10" disabled={mode !== "custom"}
            onChange={(event) => onCustomHost(event.target.value)} />
        </span>
      </label>
    </fieldset>
  );
}

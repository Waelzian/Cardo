import { useI18n } from "@/i18n/I18nProvider";
import type { AvailabilityReason } from "./pluginModel";
import { usePluginCopy } from "./usePluginCopy";
import { usePluginReasonText } from "./pluginReason";

/** 已配置但当前上下文不再可用的插件；保存前必须移除。 */
export function PluginUnavailableAlert({
  entries,
  onRemove,
}: {
  entries: [string, AvailabilityReason][];
  onRemove: () => void;
}) {
  const { t } = useI18n();
  const copy = usePluginCopy();
  const reasonText = usePluginReasonText();

  if (entries.length === 0) {
    return null;
  }

  return (
    <div className="plugin-workbench-alert" role="alert">
      <p>
        {t("gateway.plugins.unavailableTitle")}
        <button type="button" className="btn btn-small" onClick={onRemove}>
          {t("gateway.plugins.removeUnavailable")}
        </button>
      </p>
      <ul>
        {entries.map(([name, reason]) => (
          <li key={name}>
            <b>{copy.title({ name })}</b> <code className="plugin-code">{name}</code> —{" "}
            {reasonText(reason)}
          </li>
        ))}
      </ul>
    </div>
  );
}

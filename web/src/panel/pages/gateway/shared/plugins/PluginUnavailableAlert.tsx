import { useI18n } from "@/shared/i18n/I18nProvider";
import { Button } from "@/shared/components/ui/Button";
import type { AvailabilityReason } from "./pluginModel";
import { usePluginCopy } from "./usePluginCopy";
import { usePluginReasonText } from "./pluginReason";
import "./PluginWorkbench.css";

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
    <div className="f-plugin-alert" role="alert">
      <p>
        {t("gateway.plugins.unavailableTitle")}
        <Button size="small" variant="secondary" onClick={onRemove}>
          {t("gateway.plugins.removeUnavailable")}
        </Button>
      </p>
      <ul>
        {entries.map(([name, reason]) => (
          <li key={name}>
            <b>{copy.title({ name })}</b> <code className="f-plugin-code">{name}</code> —{" "}
            {reasonText(reason)}
          </li>
        ))}
      </ul>
    </div>
  );
}

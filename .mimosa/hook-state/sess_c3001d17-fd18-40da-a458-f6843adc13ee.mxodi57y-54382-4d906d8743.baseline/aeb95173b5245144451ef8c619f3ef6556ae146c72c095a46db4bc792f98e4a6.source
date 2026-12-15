import { useI18n } from "@/shared/i18n/I18nProvider";
import type { AvailabilityReason } from "./pluginModel";

/** 依赖原因与位置提示的统一文案。 */
export function usePluginReasonText() {
  const { t } = useI18n();

  return (reason: AvailabilityReason): string => {
    switch (reason.code) {
      case "requiresApiKey":
        return t("gateway.plugins.reasonRequiresApiKey");
      case "requiresConsumer":
        return t("gateway.plugins.reasonRequiresConsumer");
      case "identityCovered":
        return t("gateway.plugins.reasonIdentityCovered");
      case "generated":
        return t("gateway.plugins.reasonGenerated");
      case "upstreamScheme":
        return t("gateway.plugins.reasonUpstreamScheme", { scheme: reason.scheme });
      case "notOffered":
        return t("gateway.plugins.reasonNotOffered");
    }
  };
}

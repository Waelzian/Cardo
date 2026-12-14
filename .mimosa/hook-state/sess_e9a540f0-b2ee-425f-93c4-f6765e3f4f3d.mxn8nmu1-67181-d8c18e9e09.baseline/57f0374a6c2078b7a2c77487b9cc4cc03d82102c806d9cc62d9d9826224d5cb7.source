import { useI18n } from "@/shared/i18n/I18nProvider";

export function useAppLabels() {
  const { t } = useI18n();
  return {
    status: (value: string) => t(`apps.status.${value}` as never),
    health: (value: string) => t(`apps.health.${value}` as never),
    operation: (value: string) => t(`apps.operation.${value}` as never),
    operationStatus: (value: string) => t(`apps.opStatus.${value}` as never),
    stepStatus: (value: string) => t(`apps.step.${value}` as never),
    statusTone: (value: string) =>
      value === "running"
        ? "success"
        : value === "failed"
          ? "danger"
          : value === "deploying" || value === "removing"
            ? "info"
            : value === "pending_approval"
              ? "warning"
              : "neutral",
    healthTone: (value: string) =>
      value === "healthy"
        ? "success"
        : value === "degraded"
          ? "warning"
          : value === "offline"
            ? "danger"
            : "neutral",
  } as const;
}

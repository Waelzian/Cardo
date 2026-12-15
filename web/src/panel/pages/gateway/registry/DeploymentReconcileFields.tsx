import type { DeploymentSummary } from "@/shared/api/types";
import { FormField, Input, Switch } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function DeploymentReconcileFields({
  deployment,
  autoReconcile,
  onAutoReconcile,
  autoReconcileCooldown,
  onAutoReconcileCooldown,
}: {
  deployment: DeploymentSummary;
  autoReconcile: boolean;
  onAutoReconcile: (value: boolean) => void;
  autoReconcileCooldown: number;
  onAutoReconcileCooldown: (value: number) => void;
}) {
  const { t } = useI18n();

  return deployment.kind === "managed" ? (
    <>
      <FormField
        id="gateway-dep-auto-reconcile"
        label={t("gateway.deployment.autoReconcile")}
        hint={t("gateway.deployment.autoReconcileHint")}
      >
        <Switch checked={autoReconcile}
          onChange={(event) => onAutoReconcile(event.target.checked)} />
      </FormField>
      {autoReconcile && (
        <FormField
          id="gateway-dep-auto-reconcile-cooldown"
          label={t("gateway.deployment.autoReconcileCooldown")}
          hint={t("gateway.deployment.autoReconcileCooldownHint")}
        >
          <Input type="number" min={1} max={1440} value={autoReconcileCooldown}
            onChange={(event) => onAutoReconcileCooldown(
              Math.min(1440, Math.max(1, Number(event.target.value) || 10)),
            )} />
        </FormField>
      )}
    </>
  ) : (
    <p className="f-field__hint">{t("gateway.deployment.autoReconcileExternal")}</p>
  );
}

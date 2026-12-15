import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { breakGlassApi, errorMessage } from "@/panel/api";
import { WorkspaceSection } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { CopyButton } from "@/shared/components/ui/CopyButton";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

/** 控制面设置页：本地恢复口令（break-glass）状态与管理员轮换/启停。 */
export function BreakGlassCard() {
  const { t, lang } = useI18n();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const [password, setPassword] = useState("");
  const [generated, setGenerated] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);

  const status = useQuery({
    queryKey: ["panel-break-glass"],
    queryFn: breakGlassApi.status,
    retry: false,
  });

  const rotate = useMutation({
    mutationFn: () => breakGlassApi.rotate(password || undefined),
    onSuccess: (result) => {
      setGenerated(result.generatedPassword);
      setPassword("");
      setError(null);
      notify("success", t("settings.breakGlassRotated"));
      void queryClient.invalidateQueries({ queryKey: ["panel-break-glass"] });
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  const toggle = useMutation({
    mutationFn: (enabled: boolean) => (enabled ? breakGlassApi.enable() : breakGlassApi.disable()),
    onSuccess: () => {
      setError(null);
      void queryClient.invalidateQueries({ queryKey: ["panel-break-glass"] });
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  const enabled = status.data?.enabled === true;
  const initialized = status.data?.initialized === true;

  return (
    <WorkspaceSection
      title={t("settings.breakGlassTitle")}
      description={t("settings.breakGlassHint")}
      actions={status.data ? (
        <StatusBadge tone={enabled ? "success" : "neutral"}>
          {enabled ? t("common.enabled") : t("common.disabled")}
        </StatusBadge>
      ) : null}
    >
      {status.isError ? (
        <p className="f-form-error" role="alert">{errorMessage(status.error)}</p>
      ) : (
        <div className="f-stack">
          {status.data?.updatedAt ? (
            <p className="f-field__hint">
              {t("settings.breakGlassUpdated", { time: formatDateTime(status.data.updatedAt, lang) })}
            </p>
          ) : null}

          {!initialized ? (
            <p className="f-notice">{t("settings.breakGlassNotInitialized")}</p>
          ) : null}

          {generated ? (
            <div className="f-stack" role="status">
              <p className="f-notice">{t("settings.breakGlassOnce")}</p>
              <code className="f-code-block">{generated}</code>
              <div className="f-inline-form">
                <CopyButton value={generated} />
                <Button size="small" variant="quiet" onClick={() => setGenerated(null)}>
                  {t("recoveryCodes.saved")}
                </Button>
              </div>
            </div>
          ) : null}

          <div className="f-form-grid">
            <FormField
              id="break-glass-password"
              label={t("settings.breakGlassNewPassword")}
              hint={t("settings.breakGlassNewPasswordHint")}
            >
              <Input
                type="password"
                value={password}
                onChange={(event) => setPassword(event.target.value)}
                autoComplete="new-password"
              />
            </FormField>
          </div>

          <div className="f-inline-form">
            <Button
              variant="primary"
              busy={rotate.isPending}
              disabled={password.length > 0 && password.length < 12}
              onClick={() => rotate.mutate()}
            >
              {rotate.isPending ? t("common.saving") : t("settings.breakGlassRotate")}
            </Button>
            <Button
              variant="secondary"
              busy={toggle.isPending}
              disabled={!initialized}
              onClick={() => toggle.mutate(!enabled)}
            >
              {enabled ? t("settings.breakGlassDisable") : t("settings.breakGlassEnable")}
            </Button>
          </div>

          {error ? <p className="f-form-error" role="alert">{errorMessage(error)}</p> : null}
        </div>
      )}
    </WorkspaceSection>
  );
}

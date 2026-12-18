import { useQuery } from "@tanstack/react-query";
import { ArrowRight } from "lucide-react";
import { useState, type FormEvent } from "react";
import { Navigate, useNavigate, useSearchParams } from "react-router-dom";
import { panelAuthApi } from "@/panel/api/panelAuth";
import { useSession } from "@/panel/hooks/panelSession";
import { ApiError, errorMessage } from "@/shared/api/http";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { BootScreen } from "@/shared/components/BootScreen";
import { FocusPortalShell, FocusTask } from "@/shared/components/focus/FocusTask";
import { useI18n } from "@/shared/i18n/I18nProvider";
import type { MessageKey } from "@/shared/i18n/messages";
import { safeReturnUrl } from "@/shared/lib/returnUrl";
import "./PanelLoginPage.css";

export function PanelLoginPage() {
  const { t } = useI18n();
  const { user, loading, refresh } = useSession();
  const navigate = useNavigate();
  const [params] = useSearchParams();
  const returnUrl = safeReturnUrl(params.get("returnUrl")) ?? "/";
  const errorCode = params.get("error");
  const expired = params.get("expired") === "1";

  const config = useQuery({
    queryKey: ["panel-config"],
    queryFn: panelAuthApi.config,
    retry: false,
    staleTime: 60_000,
  });

  const [breakGlassOpen, setBreakGlassOpen] = useState(errorCode === "idp_unavailable");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [breakGlassError, setBreakGlassError] = useState<string | null>(null);

  if (loading) {
    return <BootScreen message={t("common.loading")} />;
  }

  if (user) {
    return <Navigate to={returnUrl} replace />;
  }

  const errorText = errorCode ? loginErrorText(errorCode, t) : null;

  async function submitBreakGlass(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!password) {
      return;
    }

    setBusy(true);
    setBreakGlassError(null);
    try {
      await panelAuthApi.breakGlass(password);
      await refresh();
      navigate(returnUrl, { replace: true });
    } catch (error) {
      setBreakGlassError(
        error instanceof ApiError && error.code === "break_glass_disabled"
          ? t("panelLogin.breakGlassDisabled")
          : error instanceof ApiError && error.code === "invalid_credentials"
            ? t("panelLogin.breakGlassFailed")
            : errorMessage(error),
      );
    } finally {
      setBusy(false);
    }
  }

  return (
    <FocusPortalShell>
      <FocusTask
        title={t("panelLogin.title")}
        description={t("panelLogin.subtitle")}
      >
        {expired ? (
          <p className="f-notice" role="status">{t("panelLogin.expired")}</p>
        ) : null}

        {errorText ? (
          <p className="f-task-alert" role="alert">{errorText}</p>
        ) : null}

        {config.isError ? (
          <p className="f-task-alert" role="alert">{t("panelLogin.configFailed")}</p>
        ) : null}

        <div className="panel-login-actions">
          {/* 登录会 302 到 IdP origin；表单提交受 CSP form-action 限制，用顶层链接。 */}
          <a
            className="f-button f-button--primary f-task-primary"
            href={`/auth/login?returnUrl=${encodeURIComponent(returnUrl)}`}
          >
            <span>{t("panelLogin.idpButton")}</span>
            <ArrowRight size={18} aria-hidden="true" />
          </a>
        </div>

        <details
          className="panel-login-breakglass"
          open={breakGlassOpen}
          onToggle={(event) => setBreakGlassOpen(event.currentTarget.open)}
        >
          <summary>{t("panelLogin.breakGlassTitle")}</summary>
          <p className="f-task-note">{t("panelLogin.breakGlassHint")}</p>

          {config.data?.breakGlassEnabled === false ? (
            <p className="f-task-note">{t("panelLogin.breakGlassDisabled")}</p>
          ) : (
            <form noValidate className="f-stack" onSubmit={submitBreakGlass}>
              <FormField id="panel-break-glass-password" label={t("panelLogin.breakGlassPassword")}>
                <Input
                  type="password"
                  autoComplete="current-password"
                  value={password}
                  onChange={(event) => setPassword(event.target.value)}
                />
              </FormField>
              {breakGlassError ? (
                <p className="f-form-error" role="alert">{breakGlassError}</p>
              ) : null}
              <Button type="submit" variant="secondary" busy={busy} disabled={!password}>
                {t("panelLogin.breakGlassSubmit")}
              </Button>
            </form>
          )}
        </details>
      </FocusTask>
    </FocusPortalShell>
  );
}

function loginErrorText(code: string, t: (key: MessageKey) => string): string {
  switch (code) {
    case "idp_unavailable":
      return t("panelLogin.errorIdpUnavailable");
    case "idp_login_failed":
      return t("panelLogin.errorLoginFailed");
    case "state_invalid":
      return t("panelLogin.errorState");
    case "access_denied":
      return t("panelLogin.errorDenied");
    case "code_missing":
    case "id_token_missing":
      return t("panelLogin.errorIncomplete");
    default:
      return t("panelLogin.errorGeneric");
  }
}

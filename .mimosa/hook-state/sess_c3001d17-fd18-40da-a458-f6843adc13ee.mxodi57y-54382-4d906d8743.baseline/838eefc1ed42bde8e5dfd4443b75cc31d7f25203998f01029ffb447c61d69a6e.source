import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router-dom";
import { errorMessage, fieldError, setupApi } from "@/panel/api";
import type { SetupStatus, SmtpSettingsInput } from "@/shared/api/types";
import { FocusPortalShell, FocusTask } from "@/shared/components/focus/FocusTask";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { SetupAdminStep } from "./SetupAdminStep";
import { SetupDatabaseStep } from "./SetupDatabaseStep";
import { SetupPlatformStep } from "./SetupPlatformStep";
import { SetupSteps } from "./SetupSteps";
import type { SetupFieldErrors, SetupFormChange, SetupFormState } from "./setupTypes";
import "./setup.css";

export function SetupPage() {
  const { t } = useI18n();
  const queryClient = useQueryClient();

  const status = useQuery({
    queryKey: ["setup-status"],
    queryFn: setupApi.status,
    retry: false,
    staleTime: 10_000,
  });
  const [step, setStep] = useState(1);
  const [tested, setTested] = useState<{ success: boolean; detail: string } | null>(null);
  const [testError, setTestError] = useState<string | null>(null);
  const [form, setForm] = useState<SetupFormState>({
    platformName: "Cardo",
    publicBaseUrl: window.location.origin,
    userName: "",
    email: "",
    displayName: "",
    password: "",
    confirm: "",
    smtpEnabled: false,
    smtpHost: "",
    smtpPort: "1025",
    smtpUser: "",
    smtpPassword: "",
    smtpFrom: "",
    smtpStartTls: false,
  });
  const [error, setError] = useState<unknown>(null);
  const [done, setDone] = useState(false);

  const change: SetupFormChange = (key, value) => {
    setForm((current) => ({ ...current, [key]: value }));
  };

  const testDatabase = useMutation({
    mutationFn: () => setupApi.testDatabase(),
    onSuccess: (result) => {
      setTestError(null);
      setTested({
        success: result.success,
        detail: result.serverVersion ?? result.error ?? "",
      });
    },
    onError: (err) => {
      setTested(null);
      setTestError(errorMessage(err));
    },
  });

  const smtp = (): SmtpSettingsInput | null =>
    form.smtpEnabled
      ? {
          enabled: true,
          host: form.smtpHost.trim() || null,
          port: Number(form.smtpPort) || 1025,
          user: form.smtpUser.trim() || null,
          password: form.smtpPassword || null,
          from: form.smtpFrom.trim() || null,
          useStartTls: form.smtpStartTls,
        }
      : null;

  const complete = useMutation({
    mutationFn: () =>
      setupApi.complete({
        platformName: form.platformName.trim(),
        publicBaseUrl: form.publicBaseUrl.trim().replace(/\/+$/, ""),
        userName: form.userName.trim(),
        email: form.email.trim() || null,
        displayName: form.displayName.trim() || null,
        password: form.password,
        smtp: smtp(),
      }),
    onSuccess: () => {
      setDone(true);
      queryClient.setQueryData<SetupStatus | undefined>(["setup-status"], (current) =>
        current ? { ...current, controlInitialized: true, idpInitialized: true } : current,
      );
      queryClient.invalidateQueries({ queryKey: ["setup-status"] });
    },
    onError: (err) => {
      setError(err);
    },
  });

  const loginLink = <Link className="f-task-quiet" to="/login">{t("setup.goToLogin")}</Link>;

  if (status.isLoading) {
    return (
      <FocusPortalShell>
        <FocusTask title={t("setup.title")}>
          <p className="f-task-note" role="status">{t("common.loading")}</p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  if (status.isError) {
    return (
      <FocusPortalShell>
        <FocusTask
          title={t("setup.title")}
          actions={(
            <button type="button" className="f-task-quiet" onClick={() => { void status.refetch(); }}>
              {t("common.retry")}
            </button>
          )}
        >
          <p className="f-task-alert" role="alert">{errorMessage(status.error)}</p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  if (status.data?.controlInitialized || done) {
    const identityIncomplete = !done && !status.data?.idpInitialized;

    return (
      <FocusPortalShell>
        <FocusTask title={t("setup.title")} actions={loginLink}>
          <p className="f-notice" role={identityIncomplete ? "alert" : "status"}>
            {done
              ? t("setup.success")
              : identityIncomplete
                ? t("setup.idpIncomplete")
                : t("setup.alreadyInitialized")}
          </p>
          {done && complete.data?.breakGlassPassword ? (
            <section className="setup-breakglass" aria-labelledby="setup-breakglass-title">
              <h2 id="setup-breakglass-title">{t("setup.breakGlassTitle")}</h2>
              <code>{complete.data.breakGlassPassword}</code>
              <p className="f-task-note">{t("setup.breakGlassHint")}</p>
            </section>
          ) : null}
        </FocusTask>
      </FocusPortalShell>
    );
  }

  const minLength = 8;
  const passwordValid = form.password.length >= minLength && form.password === form.confirm;
  const errors: SetupFieldErrors = {
    platformName: fieldError(error, "platformName"),
    publicBaseUrl: fieldError(error, "publicBaseUrl"),
    userName: fieldError(error, "userName"),
    email: fieldError(error, "email"),
    password: fieldError(error, "password"),
    smtpHost: fieldError(error, "smtp.host") ?? fieldError(error, "smtpHost"),
    smtpPort: fieldError(error, "smtp.port") ?? fieldError(error, "smtpPort"),
    smtpFrom: fieldError(error, "smtp.from") ?? fieldError(error, "smtpFrom"),
    smtpUser: fieldError(error, "smtp.user") ?? fieldError(error, "smtpUser"),
  };

  return (
    <FocusPortalShell wide>
      <div className="f-portal-page setup-page">
        <header className="setup-heading">
          <h1>{t("setup.title")}</h1>
          <p>{t("setup.subtitle")}</p>
        </header>

        <SetupSteps step={step} />

        {status.data?.idpReachable === false ? (
          <p className="f-task-alert setup-error" role="alert">
            {t("setup.idpUnreachable")}
          </p>
        ) : null}

        {error && !hasFieldErrors(errors) ? (
          <p className="f-task-alert setup-error" role="alert">{errorMessage(error)}</p>
        ) : null}

        {step === 1 ? (
          <SetupDatabaseStep
            tested={tested}
            testError={testError}
            testing={testDatabase.isPending}
            onTest={() => testDatabase.mutate()}
            onNext={() => setStep(2)}
          />
        ) : null}

        {step === 2 ? (
          <SetupPlatformStep
            form={form}
            errors={errors}
            valid={isOrigin(form.publicBaseUrl)}
            onChange={change}
            onBack={() => setStep(1)}
            onNext={() => setStep(3)}
          />
        ) : null}

        {step === 3 ? (
          <SetupAdminStep
            form={form}
            errors={errors}
            minLength={minLength}
            passwordValid={passwordValid}
            completing={complete.isPending}
            onChange={change}
            onBack={() => setStep(2)}
            onComplete={() => complete.mutate()}
          />
        ) : null}

        <p className="f-workspace-footer">{t("setup.finishHint")}</p>
      </div>
    </FocusPortalShell>
  );
}

function isOrigin(value: string): boolean {
  try {
    const url = new URL(value.trim());
    return (
      url.origin === value.trim().replace(/\/+$/, "")
      && (url.protocol === "http:" || url.protocol === "https:")
    );
  } catch {
    return false;
  }
}

function hasFieldErrors(errors: SetupFieldErrors): boolean {
  return Object.values(errors).some(Boolean);
}

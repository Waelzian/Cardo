import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link } from "react-router-dom";
import { authApi, errorMessage, fieldError, setupApi } from "@/api";
import type { SetupStatus, SmtpSettingsInput } from "@/api/types";
import { LoadingBlock } from "@/components/layout/Field";
import { PortalShell } from "@/components/portal/PortalShell";
import { useI18n } from "@/i18n/I18nProvider";
import { SetupAdminStep } from "./SetupAdminStep";
import { SetupDatabaseStep } from "./SetupDatabaseStep";
import { SetupPlatformStep } from "./SetupPlatformStep";
import { SetupSteps } from "./SetupSteps";
import type { SetupFieldErrors, SetupFormChange, SetupFormState } from "./setupTypes";

export function SetupPage() {
  const { t } = useI18n();
  const queryClient = useQueryClient();

  const status = useQuery({
    queryKey: ["setup-status"],
    queryFn: setupApi.status,
    retry: false,
    staleTime: 10_000,
  });
  const policy = useQuery({
    queryKey: ["security-policy"],
    queryFn: authApi.publicSecurityPolicy,
    retry: false,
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
        current ? { ...current, initialized: true } : current,
      );
      queryClient.invalidateQueries({ queryKey: ["setup-status"] });
    },
    onError: (err) => {
      setError(err);
    },
  });

  if (status.isLoading) {
    return (
      <PortalShell title={t("setup.title")}>
        <LoadingBlock label={t("common.loading")} />
      </PortalShell>
    );
  }

  if (status.data?.initialized && !done) {
    return (
      <PortalShell
        title={t("setup.title")}
        footer={<Link className="link-button" to="/login">{t("setup.goToLogin")}</Link>}
      >
        <div className="notice">{t("setup.alreadyInitialized")}</div>
      </PortalShell>
    );
  }

  if (done) {
    return (
      <PortalShell
        title={t("setup.title")}
        footer={<Link className="link-button" to="/login">{t("setup.goToLogin")}</Link>}
      >
        <div className="notice">{t("setup.success")}</div>
      </PortalShell>
    );
  }

  const minLength = policy.data?.passwordMinLength ?? 8;
  const passwordValid = form.password.length >= minLength && form.password === form.confirm;
  const errors: SetupFieldErrors = {
    platformName: fieldError(error, "platformName"),
    publicBaseUrl: fieldError(error, "publicBaseUrl"),
    userName: fieldError(error, "userName"),
    email: fieldError(error, "email"),
    password: fieldError(error, "password"),
    smtpHost: fieldError(error, "smtp.host"),
  };

  return (
    <PortalShell
      title={t("setup.title")}
      subtitle={t("setup.subtitle")}
      wide
      footer={<span>{t("setup.finishHint")}</span>}
    >
      <SetupSteps step={step} />

      {error && !hasFieldErrors(errors) ? (
        <div className="notice notice--error" role="alert" style={{ marginBottom: 14 }}>
          {errorMessage(error)}
        </div>
      ) : null}

      {step === 1 ? (
        <SetupDatabaseStep
          status={status.data}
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
    </PortalShell>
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

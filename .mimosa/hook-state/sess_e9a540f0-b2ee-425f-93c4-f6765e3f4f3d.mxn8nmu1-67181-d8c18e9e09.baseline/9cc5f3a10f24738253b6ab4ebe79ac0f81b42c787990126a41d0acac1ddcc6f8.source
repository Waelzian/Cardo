import { KeyRound, ShieldCheck } from "lucide-react";
import { useEffect, useRef } from "react";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { FormSkeleton } from "@/shared/components/ui/Feedback";
import { OtpSetup } from "@/shared/components/ui/OtpSetup";
import { useI18n } from "@/shared/i18n/I18nProvider";

export type StepUpMethod = "pwd" | "otp" | "fido" | "recovery";

/** 弹窗内的主输入框：挂载即聚焦，覆盖验证方式切换与 TOTP 绑定表单延迟出现的情况。 */
function useAutoFocus<T extends HTMLElement>() {
  const ref = useRef<T>(null);

  useEffect(() => {
    ref.current?.focus({ preventScroll: true });
  }, []);

  return ref;
}

export function StepUpVerifyForm({
  methods,
  method,
  onMethod,
  password,
  onPassword,
  code,
  onCode,
  noMethods,
}: {
  methods: StepUpMethod[];
  method: StepUpMethod;
  onMethod: (method: StepUpMethod) => void;
  password: string;
  onPassword: (value: string) => void;
  code: string;
  onCode: (value: string) => void;
  noMethods: boolean;
}) {
  const { t } = useI18n();
  const passwordRef = useRef<HTMLInputElement>(null);

  // The password field mounts later when the dialog starts on TOTP/passkey.
  useEffect(() => {
    if (method === "pwd") {
      passwordRef.current?.focus({ preventScroll: true });
    }
  }, [method]);

  return (
    <div className="f-stack">
      {noMethods ? <p className="f-notice" role="status">{t("stepUp.noMethods")}</p> : null}

      {methods.length > 1 ? (
        <div className="f-dialog-section">
          <span className="f-field__label">{t("stepUp.method")}</span>
          <div className="f-dialog-actions">
            {methods.map((option) => (
              <Button
                key={option}
                size="small"
                variant={method === option ? "primary" : "secondary"}
                aria-pressed={method === option}
                onClick={() => onMethod(option)}
              >
                {option === "pwd" ? (
                  <KeyRound size={12} strokeWidth={1.5} aria-hidden="true" />
                ) : (
                  <ShieldCheck size={12} strokeWidth={1.5} aria-hidden="true" />
                )}
                {option === "pwd"
                  ? t("stepUp.password")
                  : option === "otp"
                    ? t("stepUp.totp")
                    : option === "fido"
                      ? t("stepUp.passkey")
                      : t("stepUp.recovery")}
              </Button>
            ))}
          </div>
        </div>
      ) : null}

      {method === "pwd" ? (
        <FormField id="stepup-password" label={t("stepUp.password")}>
          <Input
            ref={passwordRef}
            type="password"
            value={password}
            onChange={(event) => onPassword(event.target.value)}
            autoComplete="current-password"
            data-autofocus
          />
        </FormField>
      ) : null}

      {method === "otp" ? <CodeField value={code} onChange={onCode} label={t("stepUp.code")} /> : null}

      {method === "recovery" ? (
        <FormField id="stepup-recovery" label={t("stepUp.recoveryCode")}>
          <Input
            className="f-task-code"
            value={code}
            onChange={(event) => onCode(event.target.value.toUpperCase().slice(0, 14))}
            autoComplete="one-time-code"
            maxLength={14}
            data-autofocus
          />
        </FormField>
      ) : null}

      {method === "fido" ? (
        <p className="f-notice">
          <ShieldCheck size={14} strokeWidth={1.5} aria-hidden="true" />
          <span> {t("stepUp.passkey")}</span>
        </p>
      ) : null}
    </div>
  );
}

export function StepUpEnrollmentForm({
  enrollment,
  code,
  onCode,
}: {
  enrollment: { secret: string; otpAuthUri: string } | null;
  code: string;
  onCode: (value: string) => void;
}) {
  const { t } = useI18n();

  if (!enrollment) {
    return <FormSkeleton label={t("common.loading")} fields={2} />;
  }

  return (
    <div className="f-stack">
      <OtpSetup secret={enrollment.secret} otpAuthUri={enrollment.otpAuthUri} />
      <CodeField value={code} onChange={onCode} label={t("stepUp.code")} />
    </div>
  );
}

function CodeField({
  value,
  onChange,
  label,
}: {
  value: string;
  onChange: (value: string) => void;
  label: string;
}) {
  const inputRef = useAutoFocus<HTMLInputElement>();
  const { t } = useI18n();

  return (
    <FormField id="stepup-code" label={label}>
      <Input
        ref={inputRef}
        className="f-task-code"
        value={value}
        onChange={(event) => onChange(event.target.value.replace(/\D/g, "").slice(0, 6))}
        inputMode="numeric"
        autoComplete="one-time-code"
        maxLength={6}
        data-autofocus
        aria-label={t("stepUp.code")}
      />
    </FormField>
  );
}

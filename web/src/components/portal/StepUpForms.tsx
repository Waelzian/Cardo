import { KeyRound, ShieldCheck } from "lucide-react";
import { OtpSetup } from "@/components/ui/OtpSetup";
import { useI18n } from "@/i18n/I18nProvider";

export type StepUpMethod = "pwd" | "otp" | "fido";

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

  return (
    <div className="stack">
      {noMethods ? <div className="notice">{t("stepUp.noMethods")}</div> : null}

      {methods.length > 1 ? (
        <div>
          <span className="field-label">{t("stepUp.method")}</span>
          <div className="row" style={{ marginTop: 6 }}>
            {methods.map((option) => (
              <button
                key={option}
                type="button"
                className={`btn btn-small${method === option ? " btn-primary" : ""}`}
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
                    : t("stepUp.passkey")}
              </button>
            ))}
          </div>
        </div>
      ) : null}

      {method === "pwd" ? (
        <div className="field-group">
          <label htmlFor="stepup-password">{t("stepUp.password")}</label>
          <div className="field">
            <input
              id="stepup-password"
              type="password"
              value={password}
              onChange={(event) => onPassword(event.target.value)}
              autoComplete="current-password"
              autoFocus
            />
          </div>
        </div>
      ) : null}

      {method === "otp" ? (
        <CodeField value={code} onChange={onCode} label={t("stepUp.code")} />
      ) : null}

      {method === "fido" ? (
        <div className="notice">
          <ShieldCheck size={14} strokeWidth={1.5} aria-hidden="true" />
          <span>{t("stepUp.passkey")}</span>
        </div>
      ) : null}
    </div>
  );
}

export function StepUpEnrollmentForm({
  enrollment,
  code,
  onCode,
  afterEnroll,
}: {
  enrollment: { secret: string; otpAuthUri: string } | null;
  code: string;
  onCode: (value: string) => void;
  afterEnroll: boolean;
}) {
  const { t } = useI18n();

  if (!enrollment) {
    return (
      <div className="loading-block">
        <span className="spinner" aria-hidden="true" />
        {t("common.loading")}
      </div>
    );
  }

  return (
    <div className="stack">
      <OtpSetup secret={enrollment.secret} otpAuthUri={enrollment.otpAuthUri} />
      {afterEnroll ? (
        <div className="notice">
          <ShieldCheck size={14} strokeWidth={1.5} aria-hidden="true" />
          <span>{t("stepUp.boundNext")}</span>
        </div>
      ) : null}
      <CodeField value={code} onChange={onCode} label={t("stepUp.code")} autoFocus />
    </div>
  );
}

function CodeField({
  value,
  onChange,
  label,
  autoFocus,
}: {
  value: string;
  onChange: (value: string) => void;
  label: string;
  autoFocus?: boolean;
}) {
  return (
    <div className="field-group">
      <label htmlFor="stepup-code">{label}</label>
      <div className="field">
        <input
          id="stepup-code"
          value={value}
          onChange={(event) => onChange(event.target.value.replace(/\D/g, "").slice(0, 6))}
          inputMode="numeric"
          autoComplete="one-time-code"
          maxLength={6}
          autoFocus={autoFocus}
          style={{ letterSpacing: "0.4em", fontSize: 16 }}
        />
      </div>
    </div>
  );
}

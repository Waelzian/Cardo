import { OtpSetup } from "@/components/ui/OtpSetup";
import { useI18n } from "@/i18n/I18nProvider";
import { isPasskeySupported } from "@/lib/webauthn";

export function LoginPasswordForm({
  userName,
  password,
  busy,
  onUserName,
  onPassword,
  onSubmit,
  onPasskey,
}: {
  userName: string;
  password: string;
  busy: boolean;
  onUserName: (value: string) => void;
  onPassword: (value: string) => void;
  onSubmit: () => void;
  onPasskey: () => void;
}) {
  const { t } = useI18n();

  return (
    <form
      className="stack"
      onSubmit={(event) => {
        event.preventDefault();
        onSubmit();
      }}
    >
      <div className="field-group">
        <label htmlFor="login-username">{t("auth.userName")}</label>
        <div className="field">
          <input
            id="login-username"
            value={userName}
            onChange={(event) => onUserName(event.target.value)}
            autoComplete="username"
            autoFocus
            maxLength={64}
          />
        </div>
      </div>

      <div className="field-group">
        <label htmlFor="login-password">{t("auth.password")}</label>
        <div className="field">
          <input
            id="login-password"
            type="password"
            value={password}
            onChange={(event) => onPassword(event.target.value)}
            autoComplete="current-password"
            maxLength={128}
          />
        </div>
      </div>

      <button
        type="submit"
        className="btn btn-primary btn-block"
        disabled={busy || !userName.trim() || !password}
      >
        {busy ? t("auth.signingIn") : t("auth.signIn")}
      </button>

      {isPasskeySupported() ? (
        <>
          <div className="divider" />
          <button type="button" className="btn btn-block" onClick={onPasskey} disabled={busy}>
            {t("auth.usePasskey")}
          </button>
        </>
      ) : null}
    </form>
  );
}

export function LoginCodeForm({
  code,
  busy,
  onCode,
  onSubmit,
  onBack,
}: {
  code: string;
  busy: boolean;
  onCode: (value: string) => void;
  onSubmit: () => void;
  onBack?: () => void;
}) {
  const { t } = useI18n();

  return (
    <form
      className="stack"
      onSubmit={(event) => {
        event.preventDefault();
        onSubmit();
      }}
    >
      <CodeInput value={code} onChange={onCode} />
      <button
        type="submit"
        className="btn btn-primary btn-block"
        disabled={busy || code.trim().length < 6}
      >
        {busy ? t("auth.verifying") : t("auth.verify")}
      </button>
      {onBack ? (
        <button type="button" className="link-button" style={{ alignSelf: "center" }} onClick={onBack}>
          {t("auth.backToPassword")}
        </button>
      ) : null}
    </form>
  );
}

export function LoginEnrollForm({
  enrollment,
  code,
  busy,
  onCode,
  onSubmit,
}: {
  enrollment: { secret: string; otpAuthUri: string };
  code: string;
  busy: boolean;
  onCode: (value: string) => void;
  onSubmit: () => void;
}) {
  const { t } = useI18n();

  return (
    <form
      className="stack"
      onSubmit={(event) => {
        event.preventDefault();
        onSubmit();
      }}
    >
      <OtpSetup secret={enrollment.secret} otpAuthUri={enrollment.otpAuthUri} />
      <CodeInput value={code} onChange={onCode} />
      <button
        type="submit"
        className="btn btn-primary btn-block"
        disabled={busy || code.trim().length < 6}
      >
        {busy ? t("auth.enrollCompleting") : t("auth.enrollComplete")}
      </button>
    </form>
  );
}

function CodeInput({ value, onChange }: { value: string; onChange: (value: string) => void }) {
  const { t } = useI18n();

  return (
    <div className="field-group">
      <label htmlFor="login-code">{t("auth.code")}</label>
      <div className="field">
        <input
          id="login-code"
          value={value}
          onChange={(event) => onChange(event.target.value.replace(/\D/g, "").slice(0, 6))}
          inputMode="numeric"
          autoComplete="one-time-code"
          maxLength={6}
          autoFocus
          style={{ letterSpacing: "0.5em", fontSize: 18 }}
        />
      </div>
    </div>
  );
}

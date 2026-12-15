import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { OtpSetup } from "@/shared/components/ui/OtpSetup";
import { useI18n } from "@/shared/i18n/I18nProvider";

export type LoginEnrollmentMethod = "totp" | "passkey";

type Props = {
  methods: string[];
  method: LoginEnrollmentMethod;
  onMethod: (method: LoginEnrollmentMethod) => void;
  enrollment: { secret: string; otpAuthUri: string } | null;
  code: string;
  onCode: (code: string) => void;
  passkeyBusy: boolean;
  onPasskey: () => void;
};

/** 登录期强制绑定：始终提供 TOTP 与 Passkey 两种入口（平台启用的）。 */
export function LoginEnrollmentForm({
  methods,
  method,
  onMethod,
  enrollment,
  code,
  onCode,
  passkeyBusy,
  onPasskey,
}: Props) {
  const { t } = useI18n();
  const hasTotp = methods.includes("totp");
  const hasPasskey = methods.includes("passkey");

  return (
    <>
      {hasTotp && hasPasskey ? (
        <div className="f-field">
          <span className="f-field__label">{t("auth.enrollMethod")}</span>
          <div className="f-dialog-actions">
            <Button
              size="small"
              variant={method === "totp" ? "primary" : "secondary"}
              aria-pressed={method === "totp"}
              onClick={() => onMethod("totp")}
            >
              {t("auth.method.totp")}
            </Button>
            <Button
              size="small"
              variant={method === "passkey" ? "primary" : "secondary"}
              aria-pressed={method === "passkey"}
              onClick={() => onMethod("passkey")}
            >
              {t("auth.method.passkey")}
            </Button>
          </div>
        </div>
      ) : null}

      {method === "totp" ? (
        <>
          {enrollment ? <OtpSetup secret={enrollment.secret} otpAuthUri={enrollment.otpAuthUri} /> : null}
          <FormField id="login-code" label={t("auth.code")}>
            <Input
              className="f-task-code"
              value={code}
              onChange={(event) => onCode(event.target.value.replace(/\D/g, "").slice(0, 6))}
              inputMode="numeric"
              autoComplete="one-time-code"
              maxLength={6}
              autoFocus
            />
          </FormField>
        </>
      ) : (
        <div className="f-stack">
          <p className="f-field__hint">{t("auth.passkeyEnrollHint")}</p>
          <Button busy={passkeyBusy} onClick={onPasskey}>
            {t("auth.createPasskey")}
          </Button>
        </div>
      )}
    </>
  );
}

import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

export type LoginMfaMethod = "totp" | "passkey" | "recovery";

type Props = {
  methods: string[];
  method: LoginMfaMethod;
  onMethod: (method: LoginMfaMethod) => void;
  code: string;
  onCode: (code: string) => void;
  passkeyBusy: boolean;
  onPasskey: () => void;
};

/** 登录第二因素：按后端 allowedMethods 只展示可用方式。 */
export function LoginMfaForm({ methods, method, onMethod, code, onCode, passkeyBusy, onPasskey }: Props) {
  const { t } = useI18n();
  const available = methods.filter(isMfaMethod);

  return (
    <>
      {available.length > 1 ? (
        <div className="f-field">
          <span className="f-field__label">{t("auth.mfaMethod")}</span>
          <div className="f-dialog-actions">
            {available.map((option) => (
              <Button
                key={option}
                size="small"
                variant={method === option ? "primary" : "secondary"}
                aria-pressed={method === option}
                onClick={() => onMethod(option)}
              >
                {t(`auth.method.${option}`)}
              </Button>
            ))}
          </div>
        </div>
      ) : null}

      {method === "totp" ? (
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
      ) : null}

      {method === "recovery" ? (
        <FormField id="login-recovery" label={t("auth.recoveryCode")}>
          <Input
            className="f-task-code"
            value={code}
            onChange={(event) => onCode(event.target.value.toUpperCase().slice(0, 14))}
            autoComplete="one-time-code"
            maxLength={14}
            autoFocus
          />
        </FormField>
      ) : null}

      {method === "recovery" ? (
        <p className="f-field__hint">{t("auth.recoveryHint")}</p>
      ) : null}

      {method === "passkey" ? (
        <div className="f-stack">
          <p className="f-field__hint">{t("auth.passkeySecondFactor")}</p>
          <Button busy={passkeyBusy} onClick={onPasskey}>
            {t("auth.usePasskey")}
          </Button>
        </div>
      ) : null}
    </>
  );
}

export function isMfaMethod(value: string): value is LoginMfaMethod {
  return value === "totp" || value === "passkey" || value === "recovery";
}

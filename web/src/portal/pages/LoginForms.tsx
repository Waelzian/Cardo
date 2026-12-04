import { FormField, Input } from "@/shared/components/ui/FormControls";
import { OtpSetup } from "@/shared/components/ui/OtpSetup";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function LoginPasswordFields({ userName, password, onUserName, onPassword }: {
  userName: string;
  password: string;
  onUserName: (value: string) => void;
  onPassword: (value: string) => void;
}) {
  const { t } = useI18n();

  return (
    <>
      <FormField id="login-username" label={t("auth.userName")}>
        <Input
          name="username"
          value={userName}
          onChange={(event) => onUserName(event.target.value)}
          autoComplete="username"
          autoFocus
          maxLength={64}
        />
      </FormField>
      <FormField id="login-password" label={t("auth.password")}>
        <Input
          name="password"
          type="password"
          value={password}
          onChange={(event) => onPassword(event.target.value)}
          autoComplete="current-password"
          maxLength={128}
        />
      </FormField>
    </>
  );
}

export function LoginCodeFields({ code, onCode, enrollment }: {
  code: string;
  onCode: (value: string) => void;
  enrollment?: { secret: string; otpAuthUri: string } | null;
}) {
  const { t } = useI18n();

  return (
    <>
      {enrollment && <OtpSetup secret={enrollment.secret} otpAuthUri={enrollment.otpAuthUri} />}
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
  );
}

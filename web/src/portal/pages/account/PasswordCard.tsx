import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage, fieldError } from "@/portal/api";
import { Button } from "@/shared/components/ui/Button";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useI18n } from "@/shared/i18n/I18nProvider";
import "./AccountWorkspace.css";

export function PasswordCard() {
  const { t } = useI18n();
  const { notify } = useToast();
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [confirm, setConfirm] = useState("");
  const [error, setError] = useState<unknown>(null);
  const [mismatch, setMismatch] = useState(false);

  const mutation = useMutation({
    mutationFn: () => accountApi.changePassword(current, next),
    onSuccess: (result) => {
      notify("success", t("account.passwordChanged", { count: result.revokedSessions }));
      setCurrent("");
      setNext("");
      setConfirm("");
      setError(null);
    },
    onError: (err) => {
      setError(err);
      notify("error", errorMessage(err));
    },
  });

  const currentError = fieldError(error, "currentPassword");
  const nextError = fieldError(error, "newPassword");

  return (
    <section className="f-workspace-section">
      <header className="account-section-head">
        <div>
          <h2>{t("account.passwordTitle")}</h2>
          <p>{t("account.passwordSubtitle")}</p>
        </div>
      </header>
      <form
        className="f-form-grid account-section-body"
        onSubmit={(event) => {
          event.preventDefault();
          setMismatch(false);
          if (next !== confirm) {
            setMismatch(true);
            return;
          }
          mutation.mutate();
        }}
      >
        <FormField
          id="password-current"
          label={t("account.currentPassword")}
          className="f-span-2"
          error={currentError}
        >
          <Input
            type="password"
            value={current}
            onChange={(event) => setCurrent(event.target.value)}
            autoComplete="current-password"
          />
        </FormField>
        <FormField id="password-new" label={t("account.newPassword")} error={nextError}>
          <Input
            type="password"
            value={next}
            onChange={(event) => setNext(event.target.value)}
            autoComplete="new-password"
          />
        </FormField>
        <FormField
          id="password-confirm"
          label={t("auth.confirmPassword")}
          error={mismatch ? t("auth.passwordMismatch") : undefined}
        >
          <Input
            type="password"
            value={confirm}
            onChange={(event) => {
              setConfirm(event.target.value);
              setMismatch(false);
            }}
            autoComplete="new-password"
          />
        </FormField>
        {error && !currentError && !nextError ? (
          <p className="f-form-error f-span-2" role="alert">{errorMessage(error)}</p>
        ) : null}
        <div className="account-actions f-span-2">
          <Button
            type="submit"
            busy={mutation.isPending}
            disabled={!current || !next}
          >
            {t("account.changePassword")}
          </Button>
        </div>
      </form>
    </section>
  );
}

import { useMutation } from "@tanstack/react-query";
import { useState } from "react";
import { accountApi, errorMessage, fieldError } from "@/api";
import { useToast } from "@/components/ui/Toast";
import { useI18n } from "@/i18n/I18nProvider";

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

  return (
    <section className="section">
      <header className="section-head">
        <div>
          <h2>{t("account.passwordTitle")}</h2>
          <p>{t("account.passwordSubtitle")}</p>
        </div>
      </header>
      <div className="section-body">
        <form
          className="form-grid"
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
          <div className="field-group span-2">
            <label htmlFor="password-current">{t("account.currentPassword")}</label>
            <div className="field">
              <input
                id="password-current"
                type="password"
                value={current}
                onChange={(event) => setCurrent(event.target.value)}
                autoComplete="current-password"
              />
            </div>
            {fieldError(error, "currentPassword") ? (
              <span className="field-error">{fieldError(error, "currentPassword")}</span>
            ) : null}
          </div>
          <div className="field-group">
            <label htmlFor="password-new">{t("account.newPassword")}</label>
            <div className="field">
              <input
                id="password-new"
                type="password"
                value={next}
                onChange={(event) => setNext(event.target.value)}
                autoComplete="new-password"
              />
            </div>
            {fieldError(error, "newPassword") ? (
              <span className="field-error">{fieldError(error, "newPassword")}</span>
            ) : null}
          </div>
          <div className="field-group">
            <label htmlFor="password-confirm">{t("auth.confirmPassword")}</label>
            <div className="field">
              <input
                id="password-confirm"
                type="password"
                value={confirm}
                onChange={(event) => setConfirm(event.target.value)}
                autoComplete="new-password"
              />
            </div>
            {mismatch ? <span className="field-error">{t("auth.passwordMismatch")}</span> : null}
          </div>
          <div className="form-actions span-2">
            <button
              type="submit"
              className="btn btn-primary"
              disabled={mutation.isPending || !current || !next}
            >
              {mutation.isPending ? t("common.saving") : t("account.changePassword")}
            </button>
          </div>
        </form>
      </div>
    </section>
  );
}

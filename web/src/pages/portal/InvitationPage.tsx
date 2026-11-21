import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useParams } from "react-router-dom";
import { authApi, errorMessage } from "@/api";
import { PortalShell } from "@/components/portal/PortalShell";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

export function InvitationPage() {
  const { t, lang } = useI18n();
  const { token } = useParams();
  const [password, setPassword] = useState("");
  const [confirm, setConfirm] = useState("");
  const [error, setError] = useState<string | null>(null);
  const [accepted, setAccepted] = useState(false);

  const preview = useQuery({
    queryKey: ["invitation", token],
    queryFn: () => authApi.invitationPreview(token!),
    enabled: Boolean(token),
    retry: false,
  });

  const policy = useQuery({
    queryKey: ["security-policy"],
    queryFn: authApi.publicSecurityPolicy,
    retry: false,
    staleTime: 60_000,
  });

  const accept = useMutation({
    mutationFn: () => authApi.acceptInvitation(token!, password),
    onSuccess: () => setAccepted(true),
    onError: (err) => setError(errorMessage(err)),
  });

  if (!token || preview.isError) {
    return (
      <PortalShell title={t("auth.invitationTitle")}>
        <div className="notice notice--error" role="alert">
          {t("auth.invalidInvitation")}
        </div>
      </PortalShell>
    );
  }

  if (preview.isLoading) {
    return (
      <PortalShell title={t("auth.invitationTitle")}>
        <div className="loading-block">
          <span className="spinner" aria-hidden="true" />
          {t("common.loading")}
        </div>
      </PortalShell>
    );
  }

  if (accepted) {
    return (
      <PortalShell
        title={t("auth.invitationTitle")}
        footer={<Link className="link-button" to="/login">{t("auth.signIn")}</Link>}
      >
        <div className="notice">{t("auth.invitationSuccess")}</div>
      </PortalShell>
    );
  }

  const minLength = policy.data?.passwordMinLength ?? 8;

  return (
    <PortalShell
      title={t("auth.invitationTitle")}
      subtitle={t("auth.invitationSubtitle")}
      footer={<Link className="link-button" to="/login">{t("auth.signIn")}</Link>}
    >
      {preview.data ? (
        <dl className="consent-meta" style={{ marginBottom: 16 }}>
          <div>
            <dt>{t("auth.userName")}</dt>
            <dd>{preview.data.userName}</dd>
          </div>
          <div>
            <dt>{t("auth.email")}</dt>
            <dd>{preview.data.email ?? "—"}</dd>
          </div>
          <div>
            <dt>{t("common.expires")}</dt>
            <dd className="tnum">{formatDateTime(preview.data.expiresAt, lang)}</dd>
          </div>
        </dl>
      ) : null}

      <form
        className="stack"
        onSubmit={(event) => {
          event.preventDefault();
          setError(null);
          if (password !== confirm) {
            setError(t("auth.passwordMismatch"));
            return;
          }
          accept.mutate();
        }}
      >
        {error ? <div className="notice notice--error" role="alert">{error}</div> : null}

        <div className="field-group">
          <label htmlFor="invite-password">{t("auth.password")}</label>
          <div className="field">
            <input
              id="invite-password"
              type="password"
              value={password}
              onChange={(event) => setPassword(event.target.value)}
              autoComplete="new-password"
              minLength={minLength}
              autoFocus
            />
          </div>
          <span className="muted" style={{ fontSize: 10.5 }}>
            {t("auth.passwordHint", { min: minLength })}
          </span>
        </div>

        <div className="field-group">
          <label htmlFor="invite-confirm">{t("auth.confirmPassword")}</label>
          <div className="field">
            <input
              id="invite-confirm"
              type="password"
              value={confirm}
              onChange={(event) => setConfirm(event.target.value)}
              autoComplete="new-password"
            />
          </div>
        </div>

        <button
          type="submit"
          className="btn btn-primary btn-block"
          disabled={accept.isPending || password.length < minLength}
        >
          {accept.isPending ? t("auth.accepting") : t("auth.acceptInvitation")}
        </button>
      </form>
    </PortalShell>
  );
}

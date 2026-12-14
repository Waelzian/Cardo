import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useParams } from "react-router-dom";
import { ApiError, authApi, errorMessage } from "@/portal/api";
import { FocusPortalShell, FocusSubmit, FocusTask } from "@/shared/components/focus/FocusTask";
import { FormField, Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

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

  const signIn = <Link className="f-task-quiet" to="/login">{t("auth.signIn")}</Link>;

  if (!token) {
    return (
      <FocusPortalShell>
        <FocusTask title={t("auth.invitationTitle")} actions={signIn}>
          <p className="f-task-alert" role="alert">{t("auth.invalidInvitation")}</p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  if (preview.isError) {
    // 只有 404/410 才是“邀请无效”；网络错误或服务端故障必须如实展示。
    const invalid = preview.error instanceof ApiError
      && (preview.error.status === 404 || preview.error.status === 410);

    return (
      <FocusPortalShell>
        <FocusTask title={t("auth.invitationTitle")} actions={signIn}>
          <p className="f-task-alert" role="alert">
            {invalid ? t("auth.invalidInvitation") : errorMessage(preview.error)}
          </p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  if (preview.isLoading) {
    return (
      <FocusPortalShell>
        <FocusTask title={t("auth.invitationTitle")}>
          <p className="f-task-note" role="status">{t("common.loading")}</p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  if (accepted) {
    return (
      <FocusPortalShell>
        <FocusTask title={t("auth.invitationTitle")} actions={signIn}>
          <p className="f-notice" role="status">{t("auth.invitationSuccess")}</p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  const minLength = policy.data?.passwordMinLength ?? 8;

  return (
    <FocusPortalShell>
      <FocusTask
        title={t("auth.invitationTitle")}
        description={t("auth.invitationSubtitle")}
        onSubmit={(event) => {
          event.preventDefault();
          setError(null);
          if (password !== confirm) {
            setError(t("auth.passwordMismatch"));
            return;
          }
          accept.mutate();
        }}
        actions={(
          <>
            <FocusSubmit disabled={accept.isPending || password.length < minLength}>
              {accept.isPending ? t("auth.accepting") : t("auth.acceptInvitation")}
            </FocusSubmit>
            {signIn}
          </>
        )}
      >
        {preview.data ? (
          <dl className="f-task-meta">
            <div>
              <dt>{t("auth.userName")}</dt>
              <dd className="f-task-record"><strong>{preview.data.userName}</strong></dd>
            </div>
            <div>
              <dt>{t("auth.email")}</dt>
              <dd className="f-task-record"><strong>{preview.data.email ?? "—"}</strong></dd>
            </div>
            <div>
              <dt>{t("common.expires")}</dt>
              <dd className="f-task-record"><strong>{formatDateTime(preview.data.expiresAt, lang)}</strong></dd>
            </div>
          </dl>
        ) : null}

        {error ? <p className="f-task-alert" role="alert">{error}</p> : null}

        <FormField
          id="invite-password"
          label={t("auth.password")}
          hint={t("auth.passwordHint", { min: minLength })}
        >
          <Input
            type="password"
            value={password}
            onChange={(event) => setPassword(event.target.value)}
            autoComplete="new-password"
            minLength={minLength}
            autoFocus
          />
        </FormField>

        <FormField id="invite-confirm" label={t("auth.confirmPassword")}>
          <Input
            type="password"
            value={confirm}
            onChange={(event) => setConfirm(event.target.value)}
            autoComplete="new-password"
          />
        </FormField>
      </FocusTask>
    </FocusPortalShell>
  );
}

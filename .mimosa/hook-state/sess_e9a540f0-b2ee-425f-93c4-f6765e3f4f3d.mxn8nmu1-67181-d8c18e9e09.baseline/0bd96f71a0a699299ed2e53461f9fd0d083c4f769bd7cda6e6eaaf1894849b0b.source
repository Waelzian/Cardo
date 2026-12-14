import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ApiError, errorMessage, portalApi } from "@/portal/api";
import { FocusPortalShell, FocusSubmit, FocusTask } from "@/shared/components/focus/FocusTask";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { Checkbox, FormField } from "@/shared/components/ui/FormControls";
import { useSession } from "@/portal/hooks/session";
import { useI18n } from "@/shared/i18n/I18nProvider";

export function ConsentPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const [params] = useSearchParams();
  const requestId = params.get("request_id") ?? "";
  const [offline, setOffline] = useState(true);

  const details = useQuery({
    queryKey: ["consent", requestId],
    queryFn: () => portalApi.consent(requestId),
    enabled: Boolean(requestId),
    retry: false,
  });

  const decide = useMutation({
    mutationFn: ({ approve }: { approve: boolean }) =>
      portalApi.decideConsent(requestId, approve, offline),
    onSuccess: (result) => {
      window.location.assign(result.redirectUrl);
    },
  });

  const title = t("consent.title");

  if (!requestId || details.isLoading || details.isError || !details.data) {
    const mismatch = details.error instanceof ApiError && details.error.code === "user_mismatch";
    return (
      <FocusPortalShell>
        <FocusTask title={title} actions={mismatch && (
          <Link className="f-task-quiet" to="/select-account">{t("accounts.title")}</Link>
        )}>
          {details.isLoading ? (
            <p className="f-task-note" role="status">{t("common.loading")}</p>
          ) : (
            <p className="f-task-alert" role="alert">
              {requestId ? errorText(details.error) : t("consent.invalid")}
            </p>
          )}
        </FocusTask>
      </FocusPortalShell>
    );
  }

  const data = details.data;
  const offlineAvailable = data.offlineAccessRequested && !data.offlineAccessGranted;
  const busy = decide.isPending || decide.isSuccess;
  const approveLabel = decide.isSuccess ? t("consent.redirecting")
    : t(decide.isPending && decide.variables.approve ? "consent.approving" : "consent.approve");

  return (
    <FocusPortalShell>
      <FocusTask
        title={title}
        description={t("consent.subtitle")}
        onSubmit={(event) => {
          event.preventDefault();
          if (!busy) decide.mutate({ approve: true });
        }}
        actions={(
          <>
            <FocusSubmit disabled={busy}>{approveLabel}</FocusSubmit>
            <button
              type="button"
              className="f-task-quiet"
              onClick={() => decide.mutate({ approve: false })}
              disabled={busy}
            >
              {t(decide.isPending && !decide.variables.approve ? "consent.approving" : "consent.deny")}
            </button>
          </>
        )}
      >
        <dl className="f-task-meta">
          <div>
            <dt>{t("consent.client")}</dt>
            <dd className="f-task-record">
              <strong>{data.clientName}</strong>
              <small>{data.clientId}</small>
              {data.clientDescription ? <p>{data.clientDescription}</p> : null}
            </dd>
          </div>
          {user ? (
            <div>
              <dt>{t("auth.userName")}</dt>
              <dd className="f-task-record">
                <strong>{user.displayName || user.userName}</strong>
                {user.displayName && user.displayName !== user.userName ? <small>{user.userName}</small> : null}
              </dd>
            </div>
          ) : null}
          {data.resourceDisplayName || data.resourceIdentifier ? (
            <div>
              <dt>{t("consent.resource")}</dt>
              <dd className="f-task-record">
                <strong>{data.resourceDisplayName ?? data.resourceIdentifier}</strong>
                {data.resourceDisplayName && data.resourceIdentifier ? <small>{data.resourceIdentifier}</small> : null}
              </dd>
            </div>
          ) : null}
        </dl>

        {data.preauthorized ? <p className="f-task-note">{t("consent.preauthorized")}</p> : null}

        <section className="f-task-permissions" aria-labelledby="consent-scopes">
          <h2 id="consent-scopes">{t("consent.scopes")}</h2>
          <ul role="list">
            {data.scopes.map((scope) => (
              <li key={scope.name}>
                <div className="f-task-record">
                  <strong>{scope.displayName}</strong>
                  <small>{scope.description ?? scope.name}</small>
                </div>
                {scope.alreadyGranted ? <StatusBadge>{t("consent.alreadyGranted")}</StatusBadge> : null}
              </li>
            ))}
          </ul>
        </section>

        {offlineAvailable ? (
          <FormField id="consent-offline" label={t("consent.offlineAccess")} hint={t("consent.offlineHint")}>
            <Checkbox checked={offline} onChange={(event) => setOffline(event.target.checked)} disabled={busy} />
          </FormField>
        ) : null}

        {decide.isError ? <p className="f-task-alert" role="alert">{errorMessage(decide.error)}</p> : null}
      </FocusTask>
    </FocusPortalShell>
  );
}

export function errorText(error: unknown): string {
  if (error instanceof ApiError) {
    switch (error.code) {
      case "invalid_request":
      case "expired":
      case "already_decided":
      case "user_mismatch":
        return error.message;
      default:
        return errorMessage(error);
    }
  }

  return errorMessage(error);
}

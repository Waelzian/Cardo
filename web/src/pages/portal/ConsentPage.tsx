import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ApiError, errorMessage, portalApi } from "@/api";
import { PortalShell } from "@/components/portal/PortalShell";
import { LoadingBlock } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";

export function ConsentPage() {
  const { t } = useI18n();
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

  if (!requestId) {
    return (
      <PortalShell title={t("consent.title")}>
        <ErrorNotice message={t("consent.invalid")} />
      </PortalShell>
    );
  }

  if (details.isLoading) {
    return (
      <PortalShell title={t("consent.title")}>
        <LoadingBlock label={t("common.loading")} />
      </PortalShell>
    );
  }

  if (details.isError || !details.data) {
    return (
      <PortalShell title={t("consent.title")}>
        <ErrorNotice
          message={errorText(details.error)}
          action={
            details.error instanceof ApiError && details.error.code === "user_mismatch" ? (
              <Link className="btn btn-small" to="/select-account">
                {t("accounts.title")}
              </Link>
            ) : null
          }
        />
      </PortalShell>
    );
  }

  const data = details.data;
  const offlineAvailable = data.offlineAccessRequested && !data.offlineAccessGranted;

  return (
    <PortalShell
      title={t("consent.title")}
      subtitle={t("consent.subtitle")}
      footer={<span>{data.clientName}</span>}
    >
      <div className="consent-head">
        <div className="consent-client">
          <span className="consent-client-mark" aria-hidden="true">
            {data.clientName.slice(0, 1).toUpperCase()}
          </span>
          <div>
            <b>{data.clientName}</b>
            <span>{data.clientId}</span>
          </div>
        </div>
        {data.clientDescription ? <p>{data.clientDescription}</p> : null}
      </div>

      {data.preauthorized ? (
        <div className="notice" style={{ marginBottom: 14 }}>
          {t("consent.preauthorized")}
        </div>
      ) : null}

      {data.resourceDisplayName || data.resourceIdentifier ? (
        <dl className="consent-meta">
          <div>
            <dt>{t("consent.resource")}</dt>
            <dd>{data.resourceDisplayName ?? data.resourceIdentifier}</dd>
          </div>
          {data.resourceIdentifier ? (
            <div>
              <dt>{t("common.id")}</dt>
              <dd className="mono">{data.resourceIdentifier}</dd>
            </div>
          ) : null}
        </dl>
      ) : null}

      <h2 className="consent-scope-title">{t("consent.scopes")}</h2>
      <ul className="consent-scopes">
        {data.scopes.map((scope) => (
          <li key={scope.name}>
            <div>
              <b>{scope.displayName}</b>
              <span>{scope.description ?? scope.name}</span>
            </div>
            {scope.alreadyGranted ? <span className="tag">{t("consent.alreadyGranted")}</span> : null}
          </li>
        ))}
      </ul>

      {offlineAvailable ? (
        <label className="check" style={{ marginTop: 14 }}>
          <input
            type="checkbox"
            checked={offline}
            onChange={(event) => setOffline(event.target.checked)}
          />
          <span>
            {t("consent.offlineAccess")}
            <span className="muted"> · {t("consent.offlineHint")}</span>
          </span>
        </label>
      ) : null}

      {decide.isError ? (
        <div className="notice notice--error" role="alert" style={{ marginTop: 14 }}>
          {errorMessage(decide.error)}
        </div>
      ) : null}

      <div className="consent-actions">
        <button
          type="button"
          className="btn btn-primary"
          onClick={() => decide.mutate({ approve: true })}
          disabled={decide.isPending}
        >
          {decide.isPending ? t("consent.approving") : t("consent.approve")}
        </button>
        <button
          type="button"
          className="btn"
          onClick={() => decide.mutate({ approve: false })}
          disabled={decide.isPending}
        >
          {t("consent.deny")}
        </button>
      </div>
    </PortalShell>
  );
}

function ErrorNotice({ message, action }: { message: string; action?: React.ReactNode }) {
  return (
    <div className="stack">
      <div className="notice notice--error" role="alert">
        {message}
      </div>
      {action}
    </div>
  );
}

export function errorText(error: unknown): string {
  if (error instanceof ApiError) {
    switch (error.code) {
      case "invalid_request":
      case "expired":
        return error.message;
      case "already_decided":
        return error.message;
      case "user_mismatch":
        return error.message;
      default:
        return errorMessage(error);
    }
  }

  return errorMessage(error);
}

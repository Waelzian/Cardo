import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ApiError, errorMessage, portalApi } from "@/api";
import { LoadingBlock } from "@/components/layout/Field";
import { PortalShell } from "@/components/portal/PortalShell";
import { useI18n } from "@/i18n/I18nProvider";

export function DevicePage() {
  const { t } = useI18n();
  const [params] = useSearchParams();
  const initial = params.get("user_code") ?? "";
  const [input, setInput] = useState(initial);
  const [code, setCode] = useState(initial);
  const [offline, setOffline] = useState(true);
  const [status, setStatus] = useState<"approved" | "denied" | null>(null);

  const details = useQuery({
    queryKey: ["device", code],
    queryFn: () => portalApi.device(code),
    enabled: Boolean(code),
    retry: false,
  });

  const decide = useMutation({
    mutationFn: ({ approve }: { approve: boolean }) =>
      portalApi.decideDevice(code, approve, offline),
    onSuccess: (result) => setStatus(result.status),
  });

  if (status) {
    return (
      <PortalShell
        title={t("device.title")}
        footer={
          <Link className="link-button" to="/account/profile">
            {t("nav.account")}
          </Link>
        }
      >
        <div className="notice" role="status">
          {status === "approved" ? t("device.approved") : t("device.denied")}
        </div>
      </PortalShell>
    );
  }

  if (!code) {
    return (
      <PortalShell title={t("device.title")} subtitle={t("device.subtitle")}>
        <form
          className="stack"
          onSubmit={(event) => {
            event.preventDefault();
            setCode(input.trim());
          }}
        >
          <div className="field-group">
            <label htmlFor="device-code">{t("device.code")}</label>
            <div className="field">
              <input
                id="device-code"
                value={input}
                onChange={(event) => setInput(event.target.value.toUpperCase())}
                placeholder={t("device.codeHint")}
                autoFocus
                autoComplete="off"
              />
            </div>
          </div>
          <button type="submit" className="btn btn-primary btn-block" disabled={!input.trim()}>
            {t("device.continue")}
          </button>
        </form>
      </PortalShell>
    );
  }

  if (details.isLoading) {
    return (
      <PortalShell title={t("device.title")}>
        <LoadingBlock label={t("device.loading")} />
      </PortalShell>
    );
  }

  if (details.isError || !details.data) {
    return (
      <PortalShell title={t("device.title")}>
        <div className="stack">
          <div className="notice notice--error" role="alert">
            {details.error instanceof ApiError && details.error.code === "invalid_user_code"
              ? t("device.invalid")
              : errorMessage(details.error)}
          </div>
          <button type="button" className="btn" onClick={() => setCode("")}>
            {t("common.back")}
          </button>
        </div>
      </PortalShell>
    );
  }

  const data = details.data;
  const offlineAvailable = data.offlineAccessRequested && !data.offlineAccessGranted;

  return (
    <PortalShell
      title={t("device.title")}
      subtitle={data.clientName}
      footer={<span className="mono">{data.userCode}</span>}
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

      {data.resourceDisplayName || data.resourceIdentifier ? (
        <dl className="consent-meta">
          <div>
            <dt>{t("device.resource")}</dt>
            <dd>{data.resourceDisplayName ?? data.resourceIdentifier}</dd>
          </div>
        </dl>
      ) : null}

      <h2 className="consent-scope-title">{t("device.scopes")}</h2>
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
          <span>{t("device.offlineAccess")}</span>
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
          {decide.isPending ? t("consent.approving") : t("device.approve")}
        </button>
        <button
          type="button"
          className="btn"
          onClick={() => decide.mutate({ approve: false })}
          disabled={decide.isPending}
        >
          {t("device.deny")}
        </button>
      </div>
    </PortalShell>
  );
}

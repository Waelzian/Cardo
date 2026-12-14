import { useMutation, useQuery } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { ApiError, errorMessage, portalApi } from "@/portal/api";
import { FocusPortalShell, FocusSubmit, FocusTask } from "@/shared/components/focus/FocusTask";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { Checkbox, FormField, Input } from "@/shared/components/ui/FormControls";
import { useI18n } from "@/shared/i18n/I18nProvider";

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
      <FocusPortalShell>
        <FocusTask
          title={t("device.title")}
          actions={<Link className="f-task-quiet" to="/account/profile">{t("nav.account")}</Link>}
        >
          <p className="f-notice" role="status">
            {status === "approved" ? t("device.approved") : t("device.denied")}
          </p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  if (!code) {
    return (
      <FocusPortalShell>
        <FocusTask
          title={t("device.title")}
          description={t("device.subtitle")}
          onSubmit={(event) => {
            event.preventDefault();
            if (input.trim()) setCode(input.trim());
          }}
          actions={<FocusSubmit disabled={!input.trim()}>{t("device.continue")}</FocusSubmit>}
        >
          <FormField id="device-code" label={t("device.code")} hint={t("device.codeHint")}>
            <Input
              value={input}
              onChange={(event) => setInput(event.target.value.toUpperCase())}
              autoFocus
              autoComplete="off"
              spellCheck={false}
            />
          </FormField>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  if (details.isLoading) {
    return (
      <FocusPortalShell>
        <FocusTask title={t("device.title")}>
          <p className="f-task-note" role="status">{t("device.loading")}</p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  if (details.isError || !details.data) {
    return (
      <FocusPortalShell>
        <FocusTask
          title={t("device.title")}
          actions={(
            <button type="button" className="f-task-quiet" onClick={() => setCode("")}>
              {t("common.back")}
            </button>
          )}
        >
          <p className="f-task-alert" role="alert">
            {details.error instanceof ApiError && details.error.code === "invalid_user_code"
              ? t("device.invalid")
              : errorMessage(details.error)}
          </p>
        </FocusTask>
      </FocusPortalShell>
    );
  }

  const data = details.data;
  const offlineAvailable = data.offlineAccessRequested && !data.offlineAccessGranted;
  const busy = decide.isPending;

  return (
    <FocusPortalShell>
      <FocusTask
        title={t("device.title")}
        description={data.clientName}
        onSubmit={(event) => {
          event.preventDefault();
          if (!busy) decide.mutate({ approve: true });
        }}
        actions={(
          <>
            <FocusSubmit disabled={busy}>
              {decide.isPending ? t("consent.approving") : t("device.approve")}
            </FocusSubmit>
            <button
              type="button"
              className="f-task-quiet"
              onClick={() => decide.mutate({ approve: false })}
              disabled={busy}
            >
              {t("device.deny")}
            </button>
          </>
        )}
      >
        <dl className="f-task-meta">
          <div>
            <dt>{t("device.client")}</dt>
            <dd className="f-task-record">
              <strong>{data.clientName}</strong>
              <small>{data.clientId}</small>
              {data.clientDescription ? <p>{data.clientDescription}</p> : null}
            </dd>
          </div>
          {data.resourceDisplayName || data.resourceIdentifier ? (
            <div>
              <dt>{t("device.resource")}</dt>
              <dd className="f-task-record">
                <strong>{data.resourceDisplayName ?? data.resourceIdentifier}</strong>
                {data.resourceDisplayName && data.resourceIdentifier ? <small>{data.resourceIdentifier}</small> : null}
              </dd>
            </div>
          ) : null}
          <div>
            <dt>{t("device.code")}</dt>
            <dd className="f-task-record"><strong>{data.userCode}</strong></dd>
          </div>
        </dl>

        <section className="f-task-permissions" aria-labelledby="device-scopes">
          <h2 id="device-scopes">{t("device.scopes")}</h2>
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
          <FormField id="device-offline" label={t("device.offlineAccess")}>
            <Checkbox
              checked={offline}
              onChange={(event) => setOffline(event.target.checked)}
              disabled={busy}
            />
          </FormField>
        ) : null}

        {decide.isError ? <p className="f-task-alert" role="alert">{errorMessage(decide.error)}</p> : null}
      </FocusTask>
    </FocusPortalShell>
  );
}

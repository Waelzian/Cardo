import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { authApi, ApiError, errorMessage } from "@/api";
import type { BrowserAccount } from "@/api/types";
import { FocusPortalShell, FocusSubmit, FocusTask } from "@/components/portal/FocusTask";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { ListSkeleton } from "@/components/ui/Feedback";
import { Radio } from "@/components/ui/FormControls";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { initials } from "@/lib/format";
import { homePathFor } from "@/lib/permissions";

export function SelectAccountPage() {
  const { t } = useI18n();
  const { setUser } = useSession();
  const navigate = useNavigate();
  const queryClient = useQueryClient();
  const [params] = useSearchParams();
  const requestId = params.get("request_id");
  const [selectedId, setSelectedId] = useState<string>();
  const [removeTarget, setRemoveTarget] = useState<BrowserAccount | null>(null);
  const [error, setError] = useState<string | null>(null);

  const accounts = useQuery({
    queryKey: ["browser-accounts"],
    queryFn: authApi.accounts,
    staleTime: 0,
  });

  const activate = useMutation({
    mutationFn: (userId: string) => authApi.activateAccount(userId),
    onSuccess: (result) => {
      // 切换账号必须清空跨账号缓存，避免上一个账号的数据与权限残留。
      queryClient.clear();
      setUser(result.user);
      queryClient.invalidateQueries({ queryKey: ["browser-accounts"] });
      continueAfterSwitch(result.user);
    },
    onError: (err, userId) => {
      const account = accounts.data?.accounts.find((item) => item.userId === userId);
      if (err instanceof ApiError && err.code === "reauth_required") {
        navigate(loginUrl(requestId, account?.userName));
        return;
      }

      setError(errorMessage(err));
    },
  });

  const remove = useMutation({
    mutationFn: (userId: string) => authApi.removeAccount(userId),
    onSuccess: (result, userId) => {
      queryClient.clear();
      setUser(result.activeUser);
      queryClient.invalidateQueries({ queryKey: ["browser-accounts"] });
      setSelectedId((selected) => selected === userId ? undefined : selected);
      setRemoveTarget(null);
      if (!result.activeUser) {
        navigate("/login", { replace: true });
      }
    },
    onError: (err) => {
      setError(errorMessage(err));
    },
  });

  function continueAfterSwitch(user: Parameters<typeof homePathFor>[0]) {
    if (requestId) {
      window.location.assign(`/connect/authorize?request_id=${encodeURIComponent(requestId)}`);
      return;
    }

    navigate(homePathFor(user), { replace: true });
  }

  function loginUrl(id: string | null, hint?: string) {
    const returnUrl = id ? `/connect/authorize?request_id=${encodeURIComponent(id)}` : "/overview";
    const query = new URLSearchParams({ returnUrl, switch: "1" });
    if (hint) {
      query.set("login_hint", hint);
    }
    return `/login?${query.toString()}`;
  }

  const list = accounts.data?.accounts ?? [];
  const selected = list.find((account) => account.userId === selectedId)
    ?? list.find((account) => account.isCurrent)
    ?? list[0];
  const addUrl = loginUrl(requestId);
  const busy = activate.isPending || remove.isPending;
  const submitDisabled = busy || (selected?.isCurrent === true && !requestId);
  const submitLabel = !selected ? t("accounts.add")
    : selected.requiresReauth && !selected.isCurrent ? t("accounts.reauthShort")
    : t(requestId ? "accounts.continue" : "accounts.switch");
  const message = error ?? (accounts.isError ? errorMessage(accounts.error) : null);

  return (
    <FocusPortalShell>
      <FocusTask
        title={t("accounts.title")}
        description={t(requestId ? "accounts.authorizationSubtitle" : "accounts.subtitle")}
        onSubmit={(event) => {
          event.preventDefault();
          if (submitDisabled || accounts.isLoading) return;

          setError(null);
          if (!selected) navigate(addUrl);
          else if (selected.isCurrent) continueAfterSwitch(null);
          else activate.mutate(selected.userId);
        }}
        actions={(
          <>
            {!accounts.isLoading && <FocusSubmit disabled={submitDisabled}>{submitLabel}</FocusSubmit>}
            {(selected || accounts.isLoading) && <Link className="f-task-quiet" to={addUrl}>{t("accounts.add")}</Link>}
          </>
        )}
      >
        {message ? <p className="f-task-alert" role="alert">{message}</p> : null}
        {accounts.isLoading ? (
          <ListSkeleton label={t("common.loading")} rows={2} />
        ) : list.length === 0 ? (
          !accounts.isError && <p className="f-task-note">{t("accounts.empty")}</p>
        ) : (
          <>
            <fieldset className="f-task-list" disabled={busy}>
              <legend className="sr-only">{t("accounts.title")}</legend>
              {list.map((account) => (
                <div className="f-task-account" key={account.userId}>
                  <label>
                    <Radio
                      name="browser-account"
                      value={account.userId}
                      checked={account.userId === selected?.userId}
                      onChange={() => setSelectedId(account.userId)}
                    />
                    <span className="f-task-monogram" aria-hidden="true">{initials(account.displayName)}</span>
                    <span className="f-task-record">
                      <strong>{account.displayName}</strong>
                      <small>{account.userName}</small>
                      {account.isCurrent ? <small>{t("accounts.current")}</small> : null}
                      {!account.isCurrent && account.requiresReauth ? <small>{t("accounts.reauthRequired")}</small> : null}
                    </span>
                  </label>
                  <button
                    type="button"
                    className="f-task-quiet"
                    aria-label={`${t("accounts.remove")}: ${account.displayName}`}
                    onClick={() => {
                      setError(null);
                      setRemoveTarget(account);
                    }}
                  >
                    {t("accounts.remove")}
                  </button>
                </div>
              ))}
            </fieldset>
            <p className="f-task-note f-task-note--small">{t("accounts.maxReached")}</p>
          </>
        )}
      </FocusTask>

      {removeTarget ? (
        <ConfirmDialog
          title={t("accounts.removeConfirm")}
          message={removeTarget.displayName}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(removeTarget.userId)}
          onClose={() => setRemoveTarget(null)}
        />
      ) : null}
    </FocusPortalShell>
  );
}

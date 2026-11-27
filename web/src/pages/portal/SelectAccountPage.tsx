import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { useNavigate, useSearchParams } from "react-router-dom";
import { authApi, ApiError, errorMessage } from "@/api";
import type { BrowserAccount } from "@/api/types";
import { PortalShell } from "@/components/portal/PortalShell";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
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
    onSuccess: (result) => {
      queryClient.clear();
      setUser(result.activeUser);
      queryClient.invalidateQueries({ queryKey: ["browser-accounts"] });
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
    const returnUrl = id ? `/connect/authorize?request_id=${id}` : "/overview";
    const query = new URLSearchParams({ returnUrl, switch: "1" });
    if (hint) {
      query.set("login_hint", hint);
    }
    return `/login?${query.toString()}`;
  }

  const list = accounts.data?.accounts ?? [];

  return (
    <PortalShell
      title={t("accounts.title")}
      subtitle={t("accounts.subtitle")}
      footer={
        <button
          type="button"
          className="link-button"
          onClick={() => navigate(loginUrl(requestId))}
        >
          {t("accounts.add")}
        </button>
      }
    >
      {error ? (
        <div className="notice notice--error" role="alert" style={{ marginBottom: 14 }}>
          {error}
        </div>
      ) : null}

      {accounts.isLoading ? (
        <div className="loading-block">
          <span className="spinner" aria-hidden="true" />
          {t("common.loading")}
        </div>
      ) : list.length === 0 ? (
        <p className="muted" style={{ margin: 0 }}>
          {t("accounts.empty")}
        </p>
      ) : (
        <div className="stack">
          {list.map((account) => (
            <div className={`account-row${account.isCurrent ? " is-current" : ""}`} key={account.userId}>
              <span className="account-avatar" aria-hidden="true">
                {initials(account.displayName)}
              </span>
              <div className="account-row-meta">
                <b>{account.displayName}</b>
                <span>{account.userName}</span>
              </div>
              {account.isCurrent ? (
                <span className="account-current">{t("accounts.current")}</span>
              ) : null}
              <button
                type="button"
                className="btn btn-small"
                onClick={() => activate.mutate(account.userId)}
                disabled={activate.isPending || account.isCurrent}
              >
                {account.requiresReauth ? t("accounts.reauthShort") : t("accounts.switch")}
              </button>
              <button
                type="button"
                className="btn btn-small btn-quiet"
                onClick={() => setRemoveTarget(account)}
              >
                {t("accounts.remove")}
              </button>
            </div>
          ))}
          <p className="muted" style={{ margin: 0, fontSize: 10.5 }}>
            {t("accounts.maxReached")}
          </p>
        </div>
      )}

      {removeTarget ? (
        <ConfirmDialog
          title={t("accounts.removeConfirm")}
          message={removeTarget.displayName}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(removeTarget.userId)}
          onClose={() => setRemoveTarget(null)}
        />
      ) : null}
    </PortalShell>
  );
}

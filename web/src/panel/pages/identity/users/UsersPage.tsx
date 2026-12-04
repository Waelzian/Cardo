import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useLayoutEffect, useRef, useState } from "react";
import { usersApi } from "@/panel/api";
import type { UserDetail, UserStatus } from "@/shared/api/types";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { DetailSkeleton } from "@/shared/components/ui/Feedback";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { withViewTransition } from "@/shared/lib/motion";
import { InvitationDialog } from "./InvitationDialog";
import { UserDetailView } from "./UserDetailView";
import { UserFormDialog } from "./UserFormDialog";
import { UsersListView, type UserStatusTab } from "./UsersListView";
import { exportUsersCsv } from "./exportUsersCsv";
import { UserSessionsDialog } from "./UserSessionsDialog";
import { useUserActions } from "./useUserActions";
import { USERS_PAGE_SIZE, useUsersData } from "./useUsersData";
import "../shared/IdentityWorkspace.css";

type ConfirmTarget = { id: string; userName: string; displayName: string; status: UserStatus };
type Confirm = { kind: "delete" | "disable" | "reset"; user: ConfirmTarget };
type View = { kind: "list" } | { kind: "detail"; id: string };

export function UsersPage() {
  const { t } = useI18n();
  const { user: sessionUser } = useSession();
  const queryClient = useQueryClient();
  const data = useUsersData();
  const actions = useUserActions();
  const canRevoke = hasPermission(sessionUser, "sessions.revoke");

  const [view, setView] = useState<View>({ kind: "list" });
  const [form, setForm] = useState<{ user: UserDetail | null } | null>(null);
  const [sessionsFor, setSessionsFor] = useState<{ id: string; name: string } | null>(null);
  const [confirm, setConfirm] = useState<Confirm | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);
  const returnTargetId = useRef<string | null>(null);

  const detailId = view.kind === "detail" ? view.id : null;
  const detail = useQuery({
    queryKey: ["user", detailId],
    queryFn: () => usersApi.get(detailId!),
    enabled: Boolean(detailId),
  });
  const detailSessions = useQuery({
    queryKey: ["user-sessions", detailId],
    queryFn: () => usersApi.sessions(detailId!),
    enabled: Boolean(detailId) && data.canSessions,
    staleTime: 15_000,
  });

  useLayoutEffect(() => {
    if (!moveFocus.current || !pane.current) return;
    moveFocus.current = false;
    const main = pane.current.closest("main");
    if (main) main.scrollTop = view.kind === "list" ? listScroll.current : 0;
    const target = view.kind === "list" && returnTargetId.current
      ? document.getElementById(returnTargetId.current) : null;
    (target ?? pane.current).focus({ preventScroll: true });
  }, [view]);

  function move(next: View) {
    const main = pane.current?.closest("main");
    if (view.kind === "list" && next.kind !== "list") listScroll.current = main?.scrollTop ?? 0;
    moveFocus.current = true;
    withViewTransition(() => setView(next));
  }

  function openDetail(id: string) {
    returnTargetId.current = `user-${id}`;
    move({ kind: "detail", id });
  }

  function onToggleStatus(target: ConfirmTarget) {
    if (target.status === "active") {
      setConfirm({ kind: "disable", user: target });
      return;
    }

    actions.setStatus.mutate({ userId: target.id, status: "active" });
  }

  function runConfirm() {
    if (!confirm) return;

    if (confirm.kind === "delete") actions.remove.mutate(confirm.user.id);
    else if (confirm.kind === "disable") actions.setStatus.mutate({ userId: confirm.user.id, status: "disabled" });
    else actions.resetMfa.mutate(confirm.user.id);

    setConfirm(null);
  }

  const tabs: { key: UserStatusTab; label: string; count?: number }[] = [
    { key: "all", label: t("users.tabs.all"), count: data.counts.data?.all },
    { key: "active", label: t("status.active"), count: data.counts.data?.active },
    { key: "pending", label: t("status.pending"), count: data.counts.data?.pending },
    { key: "disabled", label: t("status.disabled"), count: data.counts.data?.disabled },
  ];

  return (
    <div className="identity-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "detail" ? (
        detail.isError ? (
          <div className="f-load-error" role="alert">
            <h2>{t("users.loadError")}</h2>
            <p>{t("common.loadFailed")}</p>
            <Button size="small" onClick={() => { void detail.refetch(); }}>{t("common.retry")}</Button>
          </div>
        ) : detail.data ? (
          <UserDetailView
            key={detail.data.id}
            user={detail.data}
            sessionCount={detailSessions.data?.length}
            canWrite={data.canWrite}
            canSessions={data.canSessions}
            onBack={() => move({ kind: "list" })}
            onEdit={() => setForm({ user: detail.data })}
            onToggleStatus={() => onToggleStatus(detail.data)}
            onResendInvitation={() => actions.resend.mutate({
              userId: detail.data.id,
              userName: detail.data.userName,
            })}
            onResetMfa={() => setConfirm({ kind: "reset", user: detail.data })}
            onOpenSessions={() => setSessionsFor({ id: detail.data.id, name: detail.data.displayName })}
            onDelete={() => setConfirm({ kind: "delete", user: detail.data })}
          />
        ) : (
          <DetailSkeleton label={t("common.loading")} />
        )
      ) : (
        <UsersListView
          tabs={tabs}
          status={data.status}
          onStatus={data.applyStatus}
          search={data.search}
          groupId={data.groupId}
          groups={data.groups.data ?? []}
          total={data.total}
          onSearch={data.applySearch}
          onGroup={data.applyGroup}
          onExport={() => exportUsersCsv(data.rows)}
          rows={data.rows}
          selectedId={returnTargetId.current?.replace("user-", "") ?? null}
          onSelect={openDetail}
          canWrite={data.canWrite}
          onCreate={() => setForm({ user: null })}
          loading={data.list.isLoading}
          error={data.list.isError && data.rows.length === 0}
          onRetry={() => { void data.list.refetch(); }}
          page={data.page}
          pageSize={USERS_PAGE_SIZE}
          onPage={data.setPage}
          fetching={data.list.isFetching}
        />
      )}

      {form ? (
        <UserFormDialog
          user={form.user}
          groups={data.groups.data ?? []}
          roles={data.roles.data ?? []}
          onClose={() => setForm(null)}
          onSaved={(saved, invitation) => {
            setForm(null);
            queryClient.invalidateQueries({ queryKey: ["users"] });
            queryClient.invalidateQueries({ queryKey: ["user-counts"] });
            queryClient.invalidateQueries({ queryKey: ["overview"] });
            queryClient.invalidateQueries({ queryKey: ["user", saved.id] });
            if (invitation) {
              actions.showInvitation({ userName: saved.userName, info: invitation });
            }
          }}
        />
      ) : null}

      {sessionsFor ? (
        <UserSessionsDialog
          userId={sessionsFor.id}
          userName={sessionsFor.name}
          canRevoke={canRevoke}
          onClose={() => setSessionsFor(null)}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={confirm.kind === "delete" ? t("common.delete")
            : confirm.kind === "disable" ? t("users.deactivate") : t("users.resetMfa")}
          message={confirm.kind === "delete" ? t("users.deleteConfirm")
            : confirm.kind === "disable" ? t("users.deactivateConfirm") : t("users.resetMfaConfirm")}
          busy={actions.remove.isPending || actions.setStatus.isPending || actions.resetMfa.isPending}
          onConfirm={runConfirm}
          onClose={() => setConfirm(null)}
        />
      ) : null}

      {actions.invitation ? (
        <InvitationDialog notice={actions.invitation} onClose={actions.clearInvitation} />
      ) : null}
    </div>
  );
}

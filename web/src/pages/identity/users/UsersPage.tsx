import { keepPreviousData, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { groupsApi, rolesApi, usersApi } from "@/api";
import type { UserDetail, UserStatus } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useDebouncedValue } from "@/hooks/useDebouncedValue";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { InvitationDialog } from "./InvitationDialog";
import { UserFormDialog } from "./UserFormDialog";
import { UserLeaf } from "./UserLeaf";
import { UserSessionsDialog } from "./UserSessionsDialog";
import { UsersListCard, UsersOverview, type StatusTab } from "./UsersListParts";
import { useUserActions } from "./useUserActions";

type ConfirmTarget = {
  id: string;
  userName: string;
  displayName: string;
  status: UserStatus;
};

type Confirm = { kind: "delete" | "disable" | "reset"; user: ConfirmTarget };

const PAGE_SIZE = 20;

export function UsersPage() {
  const { t } = useI18n();
  const { user: sessionUser } = useSession();
  const queryClient = useQueryClient();
  const [params] = useSearchParams();
  const urlSearch = params.get("search") ?? "";

  const [search, setSearch] = useState(urlSearch);
  const [status, setStatus] = useState<StatusTab>("all");
  const [groupId, setGroupId] = useState("all");
  const [page, setPage] = useState(1);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<{ user: UserDetail | null } | null>(null);
  const [sessionsFor, setSessionsFor] = useState<{ id: string; name: string } | null>(null);
  const [confirm, setConfirm] = useState<Confirm | null>(null);

  const debouncedSearch = useDebouncedValue(search.trim(), 250);

  useEffect(() => {
    setSearch(urlSearch);
    setPage(1);
  }, [urlSearch]);

  const canWrite = hasPermission(sessionUser, "users.write");
  const canSessions = hasPermission(sessionUser, "sessions.read");
  const actions = useUserActions();

  const groups = useQuery({ queryKey: ["groups"], queryFn: groupsApi.list, staleTime: 60_000 });
  const roles = useQuery({
    queryKey: ["roles"],
    queryFn: rolesApi.list,
    enabled: canWrite,
    staleTime: 60_000,
  });

  const counts = useQuery({
    queryKey: ["user-counts"],
    queryFn: async () => {
      const [active, pending, disabled] = await Promise.all([
        usersApi.list({ status: "active", pageSize: 1 }),
        usersApi.list({ status: "pending", pageSize: 1 }),
        usersApi.list({ status: "disabled", pageSize: 1 }),
      ]);

      return {
        active: active.total,
        pending: pending.total,
        disabled: disabled.total,
        all: active.total + pending.total + disabled.total,
      };
    },
    staleTime: 30_000,
  });

  const list = useQuery({
    queryKey: ["users", { search: debouncedSearch, status, groupId, page }],
    queryFn: () =>
      usersApi.list({
        search: debouncedSearch || undefined,
        status: status === "all" ? undefined : status,
        groupId: groupId === "all" ? undefined : groupId,
        page,
        pageSize: PAGE_SIZE,
      }),
    placeholderData: keepPreviousData,
  });

  const rows = list.data?.items ?? [];

  useEffect(() => {
    if (!list.data) {
      return;
    }

    if (!selectedId || !list.data.items.some((row) => row.id === selectedId)) {
      setSelectedId(list.data.items[0]?.id ?? null);
    }
  }, [list.data, selectedId]);

  const detail = useQuery({
    queryKey: ["user", selectedId],
    queryFn: () => usersApi.get(selectedId!),
    enabled: Boolean(selectedId),
  });

  const detailSessions = useQuery({
    queryKey: ["user-sessions", selectedId],
    queryFn: () => usersApi.sessions(selectedId!),
    enabled: Boolean(selectedId) && canSessions,
    staleTime: 15_000,
  });

  function applyStatus(next: StatusTab) {
    setStatus(next);
    setPage(1);
  }

  function applySearch(next: string) {
    setSearch(next);
    setPage(1);
  }

  function applyGroup(next: string) {
    setGroupId(next);
    setPage(1);
  }

  function onToggleStatus(target: ConfirmTarget) {
    if (target.status === "active") {
      setConfirm({ kind: "disable", user: target });
      return;
    }

    actions.setStatus.mutate({ userId: target.id, status: "active" });
  }

  function runConfirm() {
    if (!confirm) {
      return;
    }

    if (confirm.kind === "delete") {
      actions.remove.mutate(confirm.user.id);
    } else if (confirm.kind === "disable") {
      actions.setStatus.mutate({ userId: confirm.user.id, status: "disabled" });
    } else {
      actions.resetMfa.mutate(confirm.user.id);
    }

    setConfirm(null);
  }

  const selectedRow = rows.find((row) => row.id === selectedId) ?? null;

  return (
    <div className="page">
      <PageHeader
        title={t("users.title")}
        subtitle={t("users.subtitle")}
        actions={
          canWrite ? (
            <button type="button" className="btn btn-primary" onClick={() => setForm({ user: null })}>
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t("users.invite")}
            </button>
          ) : null
        }
      />

      <UsersOverview counts={counts.data} status={status} onStatus={applyStatus} />

      <div className="page-body">
        <UsersListCard
          rows={rows}
          total={list.data?.total ?? 0}
          page={page}
          pageSize={PAGE_SIZE}
          search={search}
          groupId={groupId}
          groups={groups.data ?? []}
          selectedId={selectedId}
          loading={list.isLoading}
          onSearch={applySearch}
          onGroup={applyGroup}
          onPage={setPage}
          onSelect={setSelectedId}
        />

        {detail.data ? (
          <UserLeaf
            key={detail.data.id}
            user={detail.data}
            sessionCount={detailSessions.data?.length}
            canWrite={canWrite}
            canSessions={canSessions}
            onEdit={() => setForm({ user: detail.data })}
            onToggleStatus={() => {
              if (selectedRow) {
                onToggleStatus(selectedRow);
              }
            }}
            onResendInvitation={() =>
              actions.resend.mutate({
                userId: detail.data.id,
                userName: detail.data.userName,
              })
            }
            onResetMfa={() => setConfirm({ kind: "reset", user: detail.data })}
            onOpenSessions={() =>
              setSessionsFor({ id: detail.data.id, name: detail.data.displayName })
            }
            onDelete={() => setConfirm({ kind: "delete", user: detail.data })}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{list.isLoading ? t("common.loading") : t("users.empty")}</h2>
            <p>{list.isLoading ? "" : t("users.emptyHint")}</p>
          </aside>
        )}
      </div>

      {form ? (
        <UserFormDialog
          user={form.user}
          groups={groups.data ?? []}
          roles={roles.data ?? []}
          onClose={() => setForm(null)}
          onSaved={(saved, invitation) => {
            setForm(null);
            setSelectedId(saved.id);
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
          canRevoke={hasPermission(sessionUser, "sessions.revoke")}
          onClose={() => setSessionsFor(null)}
        />
      ) : null}

      {confirm ? (
        <ConfirmDialog
          title={
            confirm.kind === "delete"
              ? t("common.delete")
              : confirm.kind === "disable"
                ? t("users.deactivate")
                : t("users.resetMfa")
          }
          message={
            confirm.kind === "delete"
              ? t("users.deleteConfirm")
              : confirm.kind === "disable"
                ? t("users.deactivateConfirm")
                : t("users.resetMfaConfirm")
          }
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

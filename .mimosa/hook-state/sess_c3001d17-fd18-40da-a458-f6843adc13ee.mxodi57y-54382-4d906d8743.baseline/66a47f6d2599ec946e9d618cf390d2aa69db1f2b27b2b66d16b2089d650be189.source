import { keepPreviousData, useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { useSearchParams } from "react-router-dom";
import { groupsApi, rolesApi, usersApi } from "@/panel/api";
import { useDebouncedValue } from "@/shared/hooks/useDebouncedValue";
import { useSession } from "@/panel/hooks/panelSession";
import { hasPermission } from "@/shared/lib/permissions";
import type { UserStatusTab } from "./UsersListView";

export const USERS_PAGE_SIZE = 20;

/** Directory queries and filters for the users index. */
export function useUsersData() {
  const { user: sessionUser } = useSession();
  const [params] = useSearchParams();
  const urlSearch = params.get("search") ?? "";

  const [search, setSearch] = useState(urlSearch);
  const [status, setStatus] = useState<UserStatusTab>("all");
  const [groupId, setGroupId] = useState("all");
  const [page, setPage] = useState(1);
  const debouncedSearch = useDebouncedValue(search.trim(), 250);

  useEffect(() => {
    setSearch(urlSearch);
    setPage(1);
  }, [urlSearch]);

  const canWrite = hasPermission(sessionUser, "users.write");
  const canSessions = hasPermission(sessionUser, "sessions.read");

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
    queryFn: () => usersApi.list({
      search: debouncedSearch || undefined,
      status: status === "all" ? undefined : status,
      groupId: groupId === "all" ? undefined : groupId,
      page,
      pageSize: USERS_PAGE_SIZE,
    }),
    placeholderData: keepPreviousData,
  });

  function applyStatus(next: UserStatusTab) { setStatus(next); setPage(1); }
  function applySearch(next: string) { setSearch(next); setPage(1); }
  function applyGroup(next: string) { setGroupId(next); setPage(1); }

  return {
    search, status, groupId, page, setPage,
    applyStatus, applySearch, applyGroup,
    canWrite, canSessions,
    groups, roles, counts, list,
    rows: list.data?.items ?? [],
    total: list.data?.total ?? 0,
  };
}

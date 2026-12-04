import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useLayoutEffect, useRef, useState } from "react";
import { errorMessage, rolesApi } from "@/panel/api";
import type { Role } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { RoleDetailView } from "./RoleDetailView";
import { RoleFormDialog } from "./RoleFormDialog";
import { RolesTable } from "./RolesTable";
import "../shared/IdentityWorkspace.css";

type View = { kind: "list" } | { kind: "detail"; id: string };

export function RolesPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "roles.write");

  const [search, setSearch] = useState("");
  const [view, setView] = useState<View>({ kind: "list" });
  const [form, setForm] = useState<{ role: Role | null } | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<Role | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);

  const roles = useQuery({ queryKey: ["roles"], queryFn: rolesApi.list, staleTime: 30_000 });
  const permissions = useQuery({
    queryKey: ["role-permissions"],
    queryFn: rolesApi.permissions,
    staleTime: 300_000,
  });

  const rows = (roles.data ?? []).filter((role) => {
    const needle = search.trim().toLowerCase();
    return !needle
      || role.name.toLowerCase().includes(needle)
      || (role.description ?? "").toLowerCase().includes(needle);
  });
  const selected = view.kind === "detail" ? rows.find((role) => role.id === view.id) ?? null : null;

  const remove = useMutation({
    mutationFn: (id: string) => rolesApi.remove(id),
    onSuccess: () => {
      notify("success", t("roles.deleted"));
      queryClient.invalidateQueries({ queryKey: ["roles"] });
      setConfirmDelete(null);
      if (view.kind === "detail") move({ kind: "list" });
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  useLayoutEffect(() => {
    if (!moveFocus.current || !pane.current) return;
    moveFocus.current = false;
    const main = pane.current.closest("main");
    if (main) main.scrollTop = view.kind === "list" ? listScroll.current : 0;
    pane.current.focus({ preventScroll: true });
  }, [view]);

  function move(next: View) {
    const main = pane.current?.closest("main");
    if (view.kind === "list" && next.kind !== "list") listScroll.current = main?.scrollTop ?? 0;
    moveFocus.current = true;
    setView(next);
  }

  const builtin = (roles.data ?? []).filter((role) => role.isBuiltin).length;
  const assignments = (roles.data ?? []).reduce((sum, role) => sum + role.userCount, 0);
  const summary = [
    { label: t("roles.summary.total"), value: roles.data?.length ?? "—" },
    { label: t("roles.summary.builtin"), value: builtin },
    { label: t("roles.summary.custom"), value: (roles.data?.length ?? 0) - builtin },
    { label: t("roles.summary.assignments"), value: assignments },
  ];

  return (
    <div className="identity-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "detail" && selected ? (
        <RoleDetailView
          key={selected.id}
          role={selected}
          permissions={permissions.data ?? []}
          canWrite={canWrite}
          onBack={() => move({ kind: "list" })}
          onEdit={() => setForm({ role: selected })}
          onDelete={() => setConfirmDelete(selected)}
        />
      ) : (
        <>
          <WorkspaceHeading
            title={t("roles.title")}
            description={t("roles.subtitle")}
            actions={canWrite && (
              <Button variant="primary" onClick={() => setForm({ role: null })}>
                <Plus size={17} aria-hidden="true" />{t("roles.create")}
              </Button>
            )}
          />
          <dl className="f-summary">
            {summary.map((item) => <div key={item.label}><dt>{item.label}</dt><dd>{item.value}</dd></div>)}
          </dl>
          <div className="identity-toolbar">
            <Input
              type="search"
              value={search}
              placeholder={t("roles.searchPlaceholder")}
              aria-label={t("roles.searchPlaceholder")}
              onChange={(event) => setSearch(event.target.value)}
            />
            <span className="identity-toolbar-count">{rows.length} {t("common.rows")}</span>
          </div>
          <RolesTable
            rows={rows}
            loading={roles.isLoading}
            error={roles.isError && !roles.data}
            onRetry={() => { void roles.refetch(); }}
            onSelect={(id) => move({ kind: "detail", id })}
            onCreate={canWrite ? () => setForm({ role: null }) : undefined}
          />
        </>
      )}

      {form ? (
        <RoleFormDialog
          role={form.role}
          permissions={permissions.data ?? []}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            queryClient.invalidateQueries({ queryKey: ["roles"] });
            move({ kind: "detail", id: saved.id });
          }}
        />
      ) : null}

      {confirmDelete ? (
        <ConfirmDialog
          title={t("roles.deleteConfirm")}
          message={confirmDelete.name}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirmDelete.id)}
          onClose={() => setConfirmDelete(null)}
        />
      ) : null}
    </div>
  );
}

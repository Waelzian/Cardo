import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useLayoutEffect, useRef, useState } from "react";
import { errorMessage, groupsApi } from "@/panel/api";
import type { Group } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ConfirmDialog } from "@/shared/components/ui/ConfirmDialog";
import { Input } from "@/shared/components/ui/FormControls";
import { useToast } from "@/shared/components/ui/Toast";
import { useSession } from "@/panel/hooks/panelSession";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { hasPermission } from "@/shared/lib/permissions";
import { GroupDetailView } from "./GroupDetailView";
import { GroupFormDialog } from "./GroupFormDialog";
import { GroupRolesDialog } from "./GroupRolesDialog";
import { GroupsTable } from "./GroupsTable";
import "../shared/IdentityWorkspace.css";

type View = { kind: "list" } | { kind: "detail"; id: string };

export function GroupsPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "groups.write");

  const [search, setSearch] = useState("");
  const [view, setView] = useState<View>({ kind: "list" });
  const [form, setForm] = useState<{ group: Group | null } | null>(null);
  const [rolesFor, setRolesFor] = useState<Group | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<Group | null>(null);
  const pane = useRef<HTMLDivElement>(null);
  const listScroll = useRef(0);
  const moveFocus = useRef(false);

  const groups = useQuery({ queryKey: ["groups"], queryFn: groupsApi.list, staleTime: 30_000 });
  const rows = (groups.data ?? []).filter((group) => {
    const needle = search.trim().toLowerCase();
    return !needle
      || group.name.toLowerCase().includes(needle)
      || (group.description ?? "").toLowerCase().includes(needle);
  });
  const selected = view.kind === "detail" ? rows.find((group) => group.id === view.id) ?? null : null;

  const selectedRoles = useQuery({
    queryKey: ["group-roles", selected?.id],
    queryFn: () => groupsApi.roles(selected!.id),
    enabled: Boolean(selected),
    staleTime: 15_000,
  });

  const remove = useMutation({
    mutationFn: (id: string) => groupsApi.remove(id),
    onSuccess: () => {
      notify("success", t("groups.deleted"));
      queryClient.invalidateQueries({ queryKey: ["groups"] });
      queryClient.invalidateQueries({ queryKey: ["overview"] });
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

  function refresh() {
    queryClient.invalidateQueries({ queryKey: ["groups"] });
    queryClient.invalidateQueries({ queryKey: ["overview"] });
  }

  const memberTotal = (groups.data ?? []).reduce((sum, group) => sum + group.memberCount, 0);
  const withMembers = (groups.data ?? []).filter((group) => group.memberCount > 0).length;
  const summary = [
    { label: t("groups.summary.total"), value: groups.data?.length ?? "—" },
    { label: t("groups.summary.members"), value: memberTotal },
    { label: t("groups.summary.withMembers"), value: withMembers },
    { label: t("groups.summary.empty"), value: (groups.data?.length ?? 0) - withMembers },
  ];

  return (
    <div className="identity-workspace" ref={pane} tabIndex={-1}>
      {view.kind === "detail" && selected ? (
        <GroupDetailView
          key={selected.id}
          group={selected}
          roles={selectedRoles.data}
          rolesLoading={selectedRoles.isLoading}
          canWrite={canWrite}
          onBack={() => move({ kind: "list" })}
          onEdit={() => setForm({ group: selected })}
          onAssignRoles={() => setRolesFor(selected)}
          onDelete={() => setConfirmDelete(selected)}
        />
      ) : (
        <>
          <WorkspaceHeading
            title={t("groups.title")}
            description={t("groups.subtitle")}
            actions={canWrite && (
              <Button variant="primary" onClick={() => setForm({ group: null })}>
                <Plus size={17} aria-hidden="true" />{t("groups.create")}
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
              placeholder={t("groups.searchPlaceholder")}
              aria-label={t("groups.searchPlaceholder")}
              onChange={(event) => setSearch(event.target.value)}
            />
            <span className="identity-toolbar-count">{rows.length} {t("common.rows")}</span>
          </div>
          <GroupsTable
            rows={rows}
            loading={groups.isLoading}
            error={groups.isError && !groups.data}
            onRetry={() => { void groups.refetch(); }}
            onSelect={(id) => move({ kind: "detail", id })}
            onCreate={canWrite ? () => setForm({ group: null }) : undefined}
          />
        </>
      )}

      {form ? (
        <GroupFormDialog
          group={form.group}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            refresh();
            move({ kind: "detail", id: saved.id });
          }}
        />
      ) : null}

      {rolesFor ? (
        <GroupRolesDialog
          group={rolesFor}
          onClose={() => {
            setRolesFor(null);
            queryClient.invalidateQueries({ queryKey: ["group-roles", rolesFor.id] });
          }}
        />
      ) : null}

      {confirmDelete ? (
        <ConfirmDialog
          title={t("groups.deleteConfirm")}
          message={confirmDelete.name}
          busy={remove.isPending}
          onConfirm={() => remove.mutate(confirmDelete.id)}
          onClose={() => setConfirmDelete(null)}
        />
      ) : null}
    </div>
  );
}

import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { errorMessage, groupsApi } from "@/api";
import type { Group } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import { hasPermission } from "@/lib/permissions";
import { GroupFormDialog } from "./GroupFormDialog";
import { GroupLeaf } from "./GroupLeaf";
import { GroupRolesDialog } from "./GroupRolesDialog";

export function GroupsPage() {
  const { t, lang } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "groups.write");

  const [search, setSearch] = useState("");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<{ group: Group | null } | null>(null);
  const [rolesFor, setRolesFor] = useState<Group | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<Group | null>(null);

  const groups = useQuery({ queryKey: ["groups"], queryFn: groupsApi.list, staleTime: 30_000 });
  const rows = (groups.data ?? []).filter((group) => {
    const needle = search.trim().toLowerCase();
    return !needle
      || group.name.toLowerCase().includes(needle)
      || (group.description ?? "").toLowerCase().includes(needle);
  });

  const selected = rows.find((group) => group.id === selectedId) ?? rows[0] ?? null;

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
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  function refresh() {
    queryClient.invalidateQueries({ queryKey: ["groups"] });
    queryClient.invalidateQueries({ queryKey: ["overview"] });
  }

  const memberTotal = (groups.data ?? []).reduce((sum, group) => sum + group.memberCount, 0);
  const withMembers = (groups.data ?? []).filter((group) => group.memberCount > 0).length;

  return (
    <div className="page">
      <PageHeader
        title={t("groups.title")}
        subtitle={t("groups.subtitle")}
        actions={
          canWrite ? (
            <button type="button" className="btn btn-primary" onClick={() => setForm({ group: null })}>
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t("groups.create")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("groups.summary.total"), value: groups.data?.length ?? "—" },
          { label: t("groups.summary.members"), value: memberTotal },
          { label: t("groups.summary.withMembers"), value: withMembers },
          { label: t("groups.summary.empty"), value: (groups.data?.length ?? 0) - withMembers },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("groups.title")}>
          <div className="table-toolbar">
            <label className="field field-search">
              <span className="sr-only">{t("groups.searchPlaceholder")}</span>
              <input
                id="page-search"
                type="search"
                value={search}
                onChange={(event) => setSearch(event.target.value)}
                placeholder={t("groups.searchPlaceholder")}
              />
            </label>
            <span className="toolbar-count tnum">
              {rows.length} {t("common.rows")}
            </span>
          </div>

          {rows.length === 0 ? (
            <div className="table-empty">
              <h2>{t("groups.empty")}</h2>
            </div>
          ) : (
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>{t("common.name")}</th>
                    <th>{t("common.description")}</th>
                    <th>{t("groups.memberCount")}</th>
                    <th>{t("common.created")}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((group) => (
                    <tr
                      key={group.id}
                      className={`is-clickable${group.id === selected?.id ? " is-selected" : ""}`}
                      onClick={() => setSelectedId(group.id)}
                    >
                      <td className="cell-strong">{group.name}</td>
                      <td className="muted">{group.description || "—"}</td>
                      <td className="cell-num">{group.memberCount}</td>
                      <td className="cell-num">{formatDateTime(group.createdAt, lang)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        {selected ? (
          <GroupLeaf
            key={selected.id}
            group={selected}
            roles={selectedRoles.data}
            rolesLoading={selectedRoles.isLoading}
            canWrite={canWrite}
            onEdit={() => setForm({ group: selected })}
            onAssignRoles={() => setRolesFor(selected)}
            onDelete={() => setConfirmDelete(selected)}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("groups.empty")}</h2>
          </aside>
        )}
      </div>

      {form ? (
        <GroupFormDialog
          group={form.group}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            setSelectedId(saved.id);
            refresh();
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

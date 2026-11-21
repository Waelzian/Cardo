import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "lucide-react";
import { useState } from "react";
import { errorMessage, rolesApi } from "@/api";
import type { Role } from "@/api/types";
import { PageHeader } from "@/components/layout/PageHeader";
import { SummaryStrip } from "@/components/layout/SummaryStrip";
import { ConfirmDialog } from "@/components/ui/ConfirmDialog";
import { useToast } from "@/components/ui/Toast";
import { useSession } from "@/hooks/session";
import { useI18n } from "@/i18n/I18nProvider";
import { hasPermission } from "@/lib/permissions";
import { RoleFormDialog } from "./RoleFormDialog";
import { RoleLeaf } from "./RoleLeaf";

export function RolesPage() {
  const { t } = useI18n();
  const { user } = useSession();
  const { notify } = useToast();
  const queryClient = useQueryClient();
  const canWrite = hasPermission(user, "roles.write");

  const [search, setSearch] = useState("");
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [form, setForm] = useState<{ role: Role | null } | null>(null);
  const [confirmDelete, setConfirmDelete] = useState<Role | null>(null);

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
  const selected = rows.find((role) => role.id === selectedId) ?? rows[0] ?? null;

  const remove = useMutation({
    mutationFn: (id: string) => rolesApi.remove(id),
    onSuccess: () => {
      notify("success", t("roles.deleted"));
      queryClient.invalidateQueries({ queryKey: ["roles"] });
      setConfirmDelete(null);
    },
    onError: (error) => notify("error", errorMessage(error)),
  });

  const builtin = (roles.data ?? []).filter((role) => role.isBuiltin).length;
  const assignments = (roles.data ?? []).reduce((sum, role) => sum + role.userCount, 0);

  return (
    <div className="page">
      <PageHeader
        title={t("roles.title")}
        subtitle={t("roles.subtitle")}
        actions={
          canWrite ? (
            <button type="button" className="btn btn-primary" onClick={() => setForm({ role: null })}>
              <Plus size={14} strokeWidth={1.5} aria-hidden="true" />
              {t("roles.create")}
            </button>
          ) : null
        }
      />

      <SummaryStrip
        items={[
          { label: t("roles.summary.total"), value: roles.data?.length ?? "—" },
          { label: t("roles.summary.builtin"), value: builtin },
          { label: t("roles.summary.custom"), value: (roles.data?.length ?? 0) - builtin },
          { label: t("roles.summary.assignments"), value: assignments },
        ]}
      />

      <div className="page-body">
        <section className="list-card" aria-label={t("roles.title")}>
          <div className="table-toolbar">
            <label className="field field-search">
              <span className="sr-only">{t("roles.searchPlaceholder")}</span>
              <input
                id="page-search"
                type="search"
                value={search}
                onChange={(event) => setSearch(event.target.value)}
                placeholder={t("roles.searchPlaceholder")}
              />
            </label>
            <span className="toolbar-count tnum">
              {rows.length} {t("common.rows")}
            </span>
          </div>

          {rows.length === 0 ? (
            <div className="table-empty">
              <h2>{t("roles.empty")}</h2>
            </div>
          ) : (
            <div className="table-scroll">
              <table className="data-table">
                <thead>
                  <tr>
                    <th>{t("common.name")}</th>
                    <th>{t("common.description")}</th>
                    <th>{t("common.permissions")}</th>
                    <th>{t("roles.userCount")}</th>
                    <th>{t("roles.groupCount")}</th>
                  </tr>
                </thead>
                <tbody>
                  {rows.map((role) => (
                    <tr
                      key={role.id}
                      className={`is-clickable${role.id === selected?.id ? " is-selected" : ""}`}
                      onClick={() => setSelectedId(role.id)}
                    >
                      <td>
                        <span className="cell-strong">{role.name}</span>
                        {role.isBuiltin ? (
                          <span className="tag" style={{ marginLeft: 7 }}>
                            {t("roles.builtin")}
                          </span>
                        ) : null}
                      </td>
                      <td className="muted">{role.description || "—"}</td>
                      <td className="cell-num">{role.permissions.length}</td>
                      <td className="cell-num">{role.userCount}</td>
                      <td className="cell-num">{role.groupCount}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </section>

        {selected ? (
          <RoleLeaf
            key={selected.id}
            role={selected}
            permissions={permissions.data ?? []}
            canWrite={canWrite}
            onEdit={() => setForm({ role: selected })}
            onDelete={() => setConfirmDelete(selected)}
          />
        ) : (
          <aside className="leaf leaf-empty">
            <h2>{t("roles.empty")}</h2>
          </aside>
        )}
      </div>

      {form ? (
        <RoleFormDialog
          role={form.role}
          permissions={permissions.data ?? []}
          onClose={() => setForm(null)}
          onSaved={(saved) => {
            setForm(null);
            setSelectedId(saved.id);
            queryClient.invalidateQueries({ queryKey: ["roles"] });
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

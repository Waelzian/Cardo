import { ArrowLeft } from "lucide-react";
import type { Group, RoleRef } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { ListSkeleton } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { formatDateTime } from "@/shared/lib/format";

export function GroupDetailView({ group, roles, rolesLoading, canWrite, onBack, onEdit, onAssignRoles, onDelete }: {
  group: Group;
  roles?: RoleRef[];
  rolesLoading: boolean;
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onAssignRoles: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("groups.backToList")}
      </Button>
      <WorkspaceHeading
        title={group.name}
        description={group.description ?? undefined}
        actions={canWrite && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="secondary" onClick={onAssignRoles}>{t("groups.assignRoles")}</Button>
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      <dl className="f-meta">
        <div>
          <dt>{t("groups.memberCount")}</dt>
          <dd>{group.memberCount}</dd>
        </div>
        <div>
          <dt>{t("groups.roleCount")}</dt>
          <dd>{roles?.length ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd>{formatDateTime(group.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.id")}</dt>
          <dd className="mono">{group.id}</dd>
        </div>
      </dl>

      <section className="workspace-subsection" aria-labelledby="group-roles">
        <h2 id="group-roles">{t("groups.roleCount")}</h2>
        {rolesLoading ? (
          <ListSkeleton label={t("common.loading")} rows={2} />
        ) : roles && roles.length > 0 ? (
          <ul className="workspace-list">
            {roles.map((role) => (
              <li key={role.id}>
                <span>{role.name}</span>
                {role.isBuiltin ? <small>{t("roles.builtin")}</small> : null}
              </li>
            ))}
          </ul>
        ) : (
          <p>{t("common.none")}</p>
        )}
      </section>
    </article>
  );
}

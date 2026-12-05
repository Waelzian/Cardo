import { ArrowLeft } from "lucide-react";
import type { PermissionInfo, Role } from "@/shared/api/types";
import { WorkspaceHeading } from "@/shared/components/layout/FocusWorkspace";
import { Button } from "@/shared/components/ui/Button";
import { StatusBadge } from "@/shared/components/ui/Feedback";
import { useI18n } from "@/shared/i18n/I18nProvider";
import { permissionKey } from "@/shared/lib/permissionLabels";
import { formatDateTime } from "@/shared/lib/format";

export function RoleDetailView({ role, permissions, canWrite, onBack, onEdit, onDelete }: {
  role: Role;
  permissions: PermissionInfo[];
  canWrite: boolean;
  onBack: () => void;
  onEdit: () => void;
  onDelete: () => void;
}) {
  const { t, lang } = useI18n();
  const editable = canWrite && !role.isBuiltin;

  return (
    <article>
      <Button size="small" variant="quiet" onClick={onBack}>
        <ArrowLeft size={16} aria-hidden="true" />{t("roles.backToList")}
      </Button>
      <WorkspaceHeading
        title={role.name}
        description={role.description ?? undefined}
        status={role.isBuiltin ? <StatusBadge>{t("roles.builtin")}</StatusBadge> : undefined}
        actions={editable && (
          <>
            <Button variant="primary" onClick={onEdit}>{t("common.edit")}</Button>
            <Button variant="danger" onClick={onDelete}>{t("common.delete")}</Button>
          </>
        )}
      />

      {role.isBuiltin ? <p className="f-notice">{t("roles.systemRoleHint")}</p> : null}

      <dl className="f-meta">
        <div>
          <dt>{t("common.permissions")}</dt>
          <dd>{role.permissions.length}</dd>
        </div>
        <div>
          <dt>{t("roles.userCount")}</dt>
          <dd>{role.userCount}</dd>
        </div>
        <div>
          <dt>{t("roles.groupCount")}</dt>
          <dd>{role.groupCount}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd>{formatDateTime(role.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.id")}</dt>
          <dd className="mono">{role.id}</dd>
        </div>
      </dl>

      <section className="workspace-subsection" aria-labelledby="role-permissions">
        <h2 id="role-permissions">{t("common.permissions")}</h2>
        {role.permissions.length === 0 ? (
          <p>{t("common.none")}</p>
        ) : (
          <ul className="workspace-list">
            {role.permissions.map((value) => {
              const key = permissionKey(value);
              const info = permissions.find((item) => item.value === value);
              return (
                <li key={value}>
                  <span>{key ? t(key) : (info?.displayName ?? value)}</span>
                  <small className="mono">{value}</small>
                </li>
              );
            })}
          </ul>
        )}
      </section>
    </article>
  );
}

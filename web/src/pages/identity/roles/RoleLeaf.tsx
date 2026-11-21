import type { PermissionInfo, Role } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { useI18n } from "@/i18n/I18nProvider";
import { permissionKey } from "@/lib/permissionLabels";
import { formatDateTime } from "@/lib/format";

type Props = {
  role: Role;
  permissions: PermissionInfo[];
  canWrite: boolean;
  onEdit: () => void;
  onDelete: () => void;
};

export function RoleLeaf({ role, permissions, canWrite, onEdit, onDelete }: Props) {
  const { t, lang } = useI18n();

  return (
    <DetailLeaf
      recordLabel={`${t("roles.leafRecord")} · ${role.id.slice(0, 8)}`}
      title={role.name}
      subtitle={role.description ?? undefined}
      footerLeft="identity.roles"
      footerRight={formatDateTime(role.createdAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("common.permissions")}</dt>
          <dd className="tnum">{role.permissions.length}</dd>
        </div>
        <div>
          <dt>{t("roles.userCount")}</dt>
          <dd className="tnum">{role.userCount}</dd>
        </div>
        <div>
          <dt>{t("roles.groupCount")}</dt>
          <dd className="tnum">{role.groupCount}</dd>
        </div>
        <div>
          <dt>{t("common.status")}</dt>
          <dd>{role.isBuiltin ? t("roles.builtin") : t("roles.summary.custom")}</dd>
        </div>
      </dl>

      {canWrite && !role.isBuiltin ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : role.isBuiltin ? (
        <p className="muted" style={{ margin: "16px 0", fontSize: 11 }}>
          {t("roles.systemRoleHint")}
        </p>
      ) : null}

      <h3>{t("common.permissions")}</h3>
      <div className="leaf-list">
        {role.permissions.length === 0 ? (
          <p className="muted" style={{ margin: 0, fontSize: 11.5 }}>
            {t("common.none")}
          </p>
        ) : (
          role.permissions.map((value) => {
            const key = permissionKey(value);
            const info = permissions.find((item) => item.value === value);
            return (
              <div className="leaf-list-item" key={value}>
                <div>
                  <b>{key ? t(key) : (info?.displayName ?? value)}</b>
                  <span>{value}</span>
                </div>
              </div>
            );
          })
        )}
      </div>
    </DetailLeaf>
  );
}

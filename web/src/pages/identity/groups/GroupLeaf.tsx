import type { Group, RoleRef } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";
import { LoadingBlock } from "@/components/layout/Field";
import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";

type Props = {
  group: Group;
  roles?: RoleRef[];
  rolesLoading: boolean;
  canWrite: boolean;
  onEdit: () => void;
  onAssignRoles: () => void;
  onDelete: () => void;
};

export function GroupLeaf({
  group,
  roles,
  rolesLoading,
  canWrite,
  onEdit,
  onAssignRoles,
  onDelete,
}: Props) {
  const { t, lang } = useI18n();

  return (
    <DetailLeaf
      recordLabel={`${t("groups.leafRecord")} · ${group.id.slice(0, 8)}`}
      title={group.name}
      subtitle={group.description ?? undefined}
      footerLeft="identity.groups"
      footerRight={formatDateTime(group.createdAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("groups.memberCount")}</dt>
          <dd className="tnum">{group.memberCount}</dd>
        </div>
        <div>
          <dt>{t("groups.roleCount")}</dt>
          <dd className="tnum">{roles?.length ?? "—"}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd className="tnum">{formatDateTime(group.createdAt, lang)}</dd>
        </div>
      </dl>

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <button type="button" className="btn btn-small" onClick={onAssignRoles}>
            {t("groups.assignRoles")}
          </button>
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : null}

      <h3>{t("groups.roleCount")}</h3>
      {rolesLoading ? (
        <LoadingBlock label={t("common.loading")} />
      ) : roles && roles.length > 0 ? (
        <div className="leaf-list">
          {roles.map((role) => (
            <div className="leaf-list-item" key={role.id}>
              <div>
                <b>{role.name}</b>
                {role.isBuiltin ? <span>{t("roles.builtin")}</span> : null}
              </div>
            </div>
          ))}
        </div>
      ) : (
        <p className="muted" style={{ margin: 0, fontSize: 11.5 }}>
          {t("common.none")}
        </p>
      )}
    </DetailLeaf>
  );
}

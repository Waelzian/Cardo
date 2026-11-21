import { useI18n } from "@/i18n/I18nProvider";
import { formatDateTime } from "@/lib/format";
import type { UserDetail } from "@/api/types";
import { DetailLeaf } from "@/components/layout/DetailLeaf";

type Props = {
  user: UserDetail;
  sessionCount?: number;
  canWrite: boolean;
  canSessions: boolean;
  onEdit: () => void;
  onToggleStatus: () => void;
  onResendInvitation: () => void;
  onResetMfa: () => void;
  onOpenSessions: () => void;
  onDelete: () => void;
};

export function UserLeaf({
  user,
  sessionCount,
  canWrite,
  canSessions,
  onEdit,
  onToggleStatus,
  onResendInvitation,
  onResetMfa,
  onOpenSessions,
  onDelete,
}: Props) {
  const { t, lang } = useI18n();
  const mfa = [
    user.hasTotp ? "TOTP" : null,
    user.passkeyCount > 0 ? `${user.passkeyCount} Passkey` : null,
  ].filter(Boolean);

  return (
    <DetailLeaf
      recordLabel={`${t("users.leafRecord")} · ${user.id.slice(0, 8)}`}
      title={user.displayName}
      subtitle={[user.userName, user.email].filter(Boolean).join(" · ")}
      status={{ status: user.status }}
      footerLeft="identity.users"
      footerRight={formatDateTime(user.updatedAt, lang)}
    >
      <dl className="leaf-meta">
        <div>
          <dt>{t("users.roles")}</dt>
          <dd>{user.roles.map((role) => role.name).join(", ") || t("users.noRoles")}</dd>
        </div>
        <div>
          <dt>{t("users.groups")}</dt>
          <dd>{user.groups.map((group) => group.name).join(", ") || t("users.noGroups")}</dd>
        </div>
        <div>
          <dt>MFA</dt>
          <dd>{mfa.join(" · ") || "—"}</dd>
        </div>
        <div>
          <dt>{t("users.lastLogin")}</dt>
          <dd className="tnum">{formatDateTime(user.lastLoginAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("common.created")}</dt>
          <dd className="tnum">{formatDateTime(user.createdAt, lang)}</dd>
        </div>
        <div>
          <dt>{t("auth.email")}</dt>
          <dd>{user.emailVerifiedAt ? t("users.emailVerified") : t("users.emailUnverified")}</dd>
        </div>
        {user.invitationExpiresAt ? (
          <div>
            <dt>{t("users.invitationExpires")}</dt>
            <dd className="tnum">{formatDateTime(user.invitationExpiresAt, lang)}</dd>
          </div>
        ) : null}
        {user.isLocked ? (
          <div>
            <dt>{t("common.status")}</dt>
            <dd>{t("users.locked")}</dd>
          </div>
        ) : null}
      </dl>

      {canWrite ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onEdit}>
            {t("common.edit")}
          </button>
          <button type="button" className="btn btn-small" onClick={onToggleStatus}>
            {user.status === "active" ? t("users.deactivate") : t("users.activate")}
          </button>
          {user.status === "pending" ? (
            <button type="button" className="btn btn-small" onClick={onResendInvitation}>
              {t("users.resendInvitation")}
            </button>
          ) : null}
          <button type="button" className="btn btn-small" onClick={onResetMfa}>
            {t("users.resetMfa")}
          </button>
          {canSessions ? (
            <button type="button" className="btn btn-small" onClick={onOpenSessions}>
              {t("users.sessions")}
            </button>
          ) : null}
          <button type="button" className="btn btn-small btn-quiet" onClick={onDelete}>
            {t("common.delete")}
          </button>
        </div>
      ) : canSessions ? (
        <div className="leaf-actions">
          <button type="button" className="btn btn-small" onClick={onOpenSessions}>
            {t("users.sessions")}
          </button>
        </div>
      ) : null}

      <h3>{t("users.seeAlso")}</h3>
      <ul className="leaf-refs">
        <li className="ref ref--strong">
          <i aria-hidden="true" />
          <span>{t("users.roles")}</span>
          <b>{user.roles.length}</b>
        </li>
        <li className="ref ref--medium">
          <i aria-hidden="true" />
          <span>{t("users.groups")}</span>
          <b>{user.groups.length}</b>
        </li>
        <li className="ref ref--medium">
          <i aria-hidden="true" />
          <span>{t("account.passkeys")}</span>
          <b>{user.passkeyCount}</b>
        </li>
        <li className="ref ref--dim">
          <i aria-hidden="true" />
          <span>{t("users.sessions")}</span>
          <b>{sessionCount ?? "—"}</b>
        </li>
      </ul>
    </DetailLeaf>
  );
}
